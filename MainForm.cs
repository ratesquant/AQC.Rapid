using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACQ.Rapid
{
    public partial class MainForm : Form
    {
        private PairingClient _pairingClient;
        private WebRtcChatSession _chatSession;
        private readonly object _chatSessionLock = new object();
        private readonly Dictionary<string, ListViewItem> _fileTransferRows = new Dictionary<string, ListViewItem>();
        private readonly Dictionary<string, DateTime> _fileTransferLastLogTime = new Dictionary<string, DateTime>();
        private Color _fileListDefaultBackColor;
        private int _signalingConnected;

        public MainForm()
        {
            InitializeComponent();
            InitializeToolbarIcons();
            InitializeFileList();
            richTextBox_log.ReadOnly = true;
            richTextBox1.ReadOnly = true;
            textBox_chatInput.Enabled = false;
            button_sendChat.Enabled = false;
            toolStripStatusLabel1.Text = "Not connected";
            Shown += (sender, args) => LogActivity("Application started.");
        }

        private void InitializeToolbarIcons()
        {
            toolStripButton1.Image = CreateToolbarIcon("connect");
            toolStripButton_join.Image = CreateToolbarIcon("join");
            toolStripButton_copyLog.Image = CreateToolbarIcon("copy");

            toolStripButton1.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            toolStripButton_join.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            toolStripButton_copyLog.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
        }

        private static Bitmap CreateToolbarIcon(string action)
        {
            var image = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(image))
            using (var pen = new Pen(Color.FromArgb(37, 99, 235), 1.6f))
            using (var brush = new SolidBrush(Color.FromArgb(37, 99, 235)))
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                if (action == "connect")
                {
                    graphics.DrawLine(pen, 5, 8, 7, 8);
                    graphics.DrawLine(pen, 9, 8, 11, 8);
                    graphics.FillEllipse(brush, 1, 6, 4, 4);
                    graphics.FillEllipse(brush, 6, 6, 4, 4);
                    graphics.FillEllipse(brush, 11, 6, 4, 4);
                }
                else if (action == "join")
                {
                    graphics.DrawLine(pen, 2, 8, 11, 8);
                    graphics.DrawLine(pen, 8, 5, 11, 8);
                    graphics.DrawLine(pen, 8, 11, 11, 8);
                    graphics.DrawLine(pen, 12, 3, 12, 13);
                    graphics.DrawLine(pen, 12, 3, 15, 3);
                    graphics.DrawLine(pen, 12, 13, 15, 13);
                }
                else
                {
                    graphics.DrawRectangle(pen, 5, 2, 9, 11);
                    graphics.DrawRectangle(pen, 2, 5, 9, 10);
                    graphics.DrawLine(pen, 4, 8, 8, 8);
                    graphics.DrawLine(pen, 4, 10, 8, 10);
                }
            }

            return image;
        }

        private async void createPairing_Click(object sender, EventArgs e)
        {
            var code = PairingClient.GeneratePairingCode();
            await StartPairingAsync(code, true);
            if (_pairingClient == null)
            {
                return;
            }

            Clipboard.SetText(code);
            MessageBox.Show(this,
                "Share this one-time code with the other person. It has been copied to the clipboard:\r\n\r\n" + code,
                "Pairing code",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private async void joinPairing_Click(object sender, EventArgs e)
        {
            var code = PromptForPairingCode();
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            await StartPairingAsync(code.Trim(), false);
        }

        private async Task StartPairingAsync(string code, bool isHost)
        {
            DisposePairingClient();
            LogActivity(isHost ? "Connecting to signaling as code creator..." : "Connecting to signaling with a pairing code...");
            var client = new PairingClient();
            _pairingClient = client;
            client.MessageReceived += PairingMessageReceived;
            client.Faulted += PairingFaulted;

            try
            {
                await client.ConnectAsync(code, isHost, CancellationToken.None);
                Interlocked.Exchange(ref _signalingConnected, 1);
                LogActivity("Connected to signaling; waiting for peer.");
                SetStatus(isHost ? "Waiting for the other person to join..." : "Connected to signaling; waiting for peer...");
            }
            catch (Exception exception)
            {
                LogActivity("Connection failed: " + DescribeConnectionFailure(exception, code));
                if (ReferenceEquals(_pairingClient, client))
                {
                    DisposePairingClient();
                }

                MessageBox.Show(this, exception.Message, "Could not connect", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string DescribeConnectionFailure(Exception exception, string pairingCode)
        {
            var details = new StringBuilder();
            for (var current = exception; current != null; current = current.InnerException)
            {
                if (details.Length > 0)
                {
                    details.Append(" --> ");
                }

                details.Append(current.GetType().Name).Append(": ").Append(current.Message);
                var webSocketException = current as System.Net.WebSockets.WebSocketException;
                if (webSocketException != null)
                {
                    details.Append(" [WebSocketError=").Append(webSocketException.WebSocketErrorCode).Append(']');
                }

                var socketException = current as System.Net.Sockets.SocketException;
                if (socketException != null)
                {
                    details.Append(" [SocketError=").Append(socketException.SocketErrorCode)
                        .Append(", NativeError=").Append(socketException.NativeErrorCode).Append(']');
                }
            }

            var message = details.ToString().Replace('\r', ' ').Replace('\n', ' ');
            return string.IsNullOrEmpty(pairingCode) ? message : message.Replace(pairingCode, "[redacted]");
        }

        private async void PairingMessageReceived(PairingMessage message)
        {
            if (message.Type == "peer-joined" || message.Type == "paired")
            {
                Interlocked.Exchange(ref _signalingConnected, 1);
                LogActivity("Peer connected to signaling.");
                StartWebRtcChat(message.Type == "peer-joined");
                SetStatus("Peer connected to signaling; negotiating direct WebRTC connection.");
            }
            else if (message.Type == "peer-left")
            {
                LogActivity("Peer disconnected from signaling.");
                DisposeWebRtcChatSession();
                SetStatus("Peer disconnected.");
            }
            else if (message.Type == "closed")
            {
                Interlocked.Exchange(ref _signalingConnected, 0);
                LogActivity("Signaling connection closed by the server or peer.");
                DisposeWebRtcChatSession();
                SetStatus("Signaling connection closed.");
            }
            else if (message.Type == "offer" || message.Type == "answer" || message.Type == "ice")
            {
                var session = _chatSession;
                if (session == null)
                {
                    LogActivity("Received WebRTC signaling before the peer session was ready.");
                    return;
                }

                try
                {
                    await session.HandleSignalAsync(message.Type, message.Payload);
                }
                catch (Exception exception)
                {
                    LogActivity("WebRTC negotiation failed (" + exception.GetType().Name + ").");
                    SetStatus("WebRTC negotiation failed: " + exception.Message);
                }
            }
        }

        private void StartWebRtcChat(bool isOfferer)
        {
            WebRtcChatSession session;
            lock (_chatSessionLock)
            {
                if (_chatSession != null)
                {
                    return;
                }

                try
                {
                    session = new WebRtcChatSession(_pairingClient, isOfferer);
                }
                catch (Exception exception)
                {
                    LogActivity("Could not create WebRTC session (" + exception.GetType().Name + ").");
                    SetStatus("Could not create WebRTC session: " + exception.Message);
                    return;
                }

                _chatSession = session;
            }

            session.ChatMessageReceived += ChatMessageReceived;
            session.ChatAvailabilityChanged += ChatAvailabilityChanged;
            session.StatusChanged += ChatSessionStatusChanged;
            session.Faulted += ChatSessionFaulted;
            session.IncomingFileOffered += IncomingFileOffered;
            session.FileTransferProgressChanged += FileTransferProgressChanged;
            session.PerformanceDiagnostic += PerformanceDiagnosticReceived;
            session.SetPerformanceLogging(toolStripButton_performance.Checked);

            if (isOfferer)
            {
                StartOfferAsync(session);
            }
        }

        private async void StartOfferAsync(WebRtcChatSession session)
        {
            try
            {
                await session.StartAsync();
            }
            catch (Exception exception)
            {
                LogActivity("Could not start WebRTC negotiation (" + exception.GetType().Name + ").");
                SetStatus("Could not start WebRTC negotiation: " + exception.Message);
            }
        }

        private void ChatMessageReceived(string message)
        {
            AppendChatMessage("Peer", message);
        }

        private void InitializeFileList()
        {
            listView_files.View = View.Details;
            listView_files.FullRowSelect = true;
            listView_files.Columns.Add("File", 180);
            listView_files.Columns.Add("Size", 80);
            listView_files.Columns.Add("Progress", 170);
            listView_files.Columns.Add("Speed", 90);
            listView_files.Columns.Add("ETA", 70);
            listView_files.Columns.Add("Status", 120);
            _fileListDefaultBackColor = listView_files.BackColor;
            listView_files.AllowDrop = true;
            listView_files.DragEnter += FileListDragEnter;
            listView_files.DragOver += FileListDragOver;
            listView_files.DragLeave += FileListDragLeave;
            listView_files.DragDrop += FileListDragDrop;
            listView_files.DoubleClick += FileListDoubleClick;
        }

        private void FileListDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) && textBox_chatInput.Enabled)
            {
                e.Effect = DragDropEffects.Copy;
                listView_files.BackColor = Color.Honeydew;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void FileListDragOver(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) && textBox_chatInput.Enabled
                ? DragDropEffects.Copy
                : DragDropEffects.None;
        }

        private void FileListDragLeave(object sender, EventArgs e)
        {
            listView_files.BackColor = _fileListDefaultBackColor;
        }

        private async void FileListDragDrop(object sender, DragEventArgs e)
        {
            listView_files.BackColor = _fileListDefaultBackColor;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop) || !textBox_chatInput.Enabled || _chatSession == null)
            {
                return;
            }

            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null)
            {
                return;
            }

            foreach (var path in paths)
            {
                try
                {
                    await _chatSession.SendFileAsync(path);
                }
                catch (Exception exception)
                {
                    LogActivity("File upload failed (" + exception.GetType().Name + "): " + exception.Message);
                    MessageBox.Show(this, exception.Message, "File transfer failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void IncomingFileOffered(object sender, IncomingFileOfferEventArgs e)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            BeginInvoke(new Action(() =>
            {
                var session = _chatSession;
                if (session == null)
                {
                    return;
                }

                var answer = MessageBox.Show(this,
                    "The peer wants to send this file:\r\n\r\n" + e.FileName + "\r\n" + FormatFileSize(e.FileSize) + "\r\n\r\nAccept and save it to your Downloads folder?",
                    "Incoming file",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                try
                {
                    if (answer == DialogResult.Yes)
                    {
                        var downloads = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                        session.AcceptIncomingFile(e.TransferId, downloads);
                    }
                    else
                    {
                        session.RejectIncomingFile(e.TransferId);
                    }
                }
                catch (Exception exception)
                {
                    LogActivity("Could not handle incoming file offer (" + exception.GetType().Name + "): " + exception.Message);
                    MessageBox.Show(this, exception.Message, "File transfer error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }));
        }

        private void FileTransferProgressChanged(object sender, FileTransferProgressEventArgs e)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action<object, FileTransferProgressEventArgs>(FileTransferProgressChanged), sender, e);
                return;
            }

            ListViewItem item;
            if (!_fileTransferRows.TryGetValue(e.TransferId, out item))
            {
                var directionName = (e.IsUpload ? "Upload: " : "Download: ") + e.FileName;
                item = new ListViewItem(directionName);
                for (var index = 0; index < 5; index++)
                {
                    item.SubItems.Add(string.Empty);
                }

                listView_files.Items.Add(item);
                _fileTransferRows.Add(e.TransferId, item);
            }

            item.SubItems[1].Text = FormatFileSize(e.TotalBytes);
            var percent = e.TotalBytes == 0 ? 100 : (int)(100.0 * e.TransferredBytes / e.TotalBytes);
            item.SubItems[2].Text = FormatFileSize(e.TransferredBytes) + " / " + FormatFileSize(e.TotalBytes) + " (" + percent + "%)";
            item.SubItems[3].Text = e.BytesPerSecond > 0 ? FormatFileSize((long)e.BytesPerSecond) + "/s" : "--";
            var remainingBytes = Math.Max(0, e.TotalBytes - e.TransferredBytes);
            item.SubItems[4].Text = e.BytesPerSecond > 0 && e.Status != "Complete"
                ? TimeSpan.FromSeconds(remainingBytes / e.BytesPerSecond).ToString(@"h\:mm\:ss")
                : "--";
            item.SubItems[5].Text = e.Status;
            item.Tag = e.LocalPath;

            if (e.Status == "Uploading" || e.Status == "Downloading")
            {
                DateTime lastLogTime;
                if (!_fileTransferLastLogTime.TryGetValue(e.TransferId, out lastLogTime) || DateTime.Now - lastLogTime >= TimeSpan.FromSeconds(5))
                {
                    _fileTransferLastLogTime[e.TransferId] = DateTime.Now;
                    LogActivity((e.IsUpload ? "Upload" : "Download") + " progress: " + e.FileName + " — " +
                        item.SubItems[2].Text + ", " + item.SubItems[3].Text + ".");
                }
            }
            else if (e.Status == "Complete" || e.Status == "Failed" || e.Status == "Rejected" || e.Status == "Interrupted")
            {
                _fileTransferLastLogTime.Remove(e.TransferId);
            }

            if (e.Status == "Complete")
            {
                LogTransferActivity(e.IsUpload ? "Upload" : "Download", e.FileName, true);
            }
            else if (e.Status == "Rejected" || e.Status == "Failed" || e.Status == "Cancelled" || e.Status == "Interrupted")
            {
                LogTransferActivity(e.IsUpload ? "Upload" : "Download", e.FileName, false);
            }
        }

        private static string FormatFileSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            var size = (double)bytes;
            var unit = 0;
            while (size >= 1024 && unit < units.Length - 1)
            {
                size /= 1024;
                unit++;
            }

            return unit == 0 ? size.ToString("0") + " " + units[unit] : size.ToString("0.##") + " " + units[unit];
        }

        private void FileListDoubleClick(object sender, EventArgs e)
        {
            var item = listView_files.SelectedItems.Count == 0 ? null : listView_files.SelectedItems[0];
            var path = item == null || item.SubItems[5].Text != "Complete" ? null : item.Tag as string;
            if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
            {
                return;
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception exception)
            {
                LogActivity("Could not open file location (" + exception.GetType().Name + "): " + exception.Message);
            }
        }

        private void ChatAvailabilityChanged(bool available)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action<bool>(ChatAvailabilityChanged), available);
                return;
            }

            textBox_chatInput.Enabled = available;
            button_sendChat.Enabled = available;
            if (available)
            {
                textBox_chatInput.Focus();
            }
        }

        private void ChatSessionStatusChanged(string message)
        {
            LogActivity(message);
            SetStatus(message);
        }

        private void PerformanceDiagnosticReceived(string message)
        {
            LogActivity("PERF " + message);
        }

        private void performanceLogging_Click(object sender, EventArgs e)
        {
            var enabled = toolStripButton_performance.Checked;
            toolStripButton_performance.Text = enabled ? "Perf: On" : "Perf: Off";
            if (_chatSession != null)
            {
                _chatSession.SetPerformanceLogging(enabled);
            }

            LogActivity(enabled
                ? "Detailed performance logging enabled; transfer stage timings are collected in memory."
                : "Detailed performance logging disabled.");
        }

        private void copyLog_Click(object sender, EventArgs e)
        {
            var logText = richTextBox_log.Text;
            if (string.IsNullOrEmpty(logText))
            {
                SetStatus("There is no activity log to copy yet.");
                return;
            }

            try
            {
                Clipboard.SetText(logText);
                SetStatus("Activity log copied to the clipboard.");
            }
            catch (Exception exception) when (exception is System.Runtime.InteropServices.ExternalException ||
                exception is System.Threading.ThreadStateException || exception is InvalidOperationException)
            {
                LogActivity("Could not copy the activity log (" + exception.GetType().Name + "): " + exception.Message);
                MessageBox.Show(this, exception.Message, "Could not copy log", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ChatSessionFaulted(Exception exception)
        {
            LogActivity("WebRTC/chat error (" + exception.GetType().Name + ").");
            SetStatus("WebRTC/chat error: " + exception.Message);
        }

        private void AppendChatMessage(string sender, string message)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            if (richTextBox1.InvokeRequired)
            {
                BeginInvoke(new Action<string, string>(AppendChatMessage), sender, message);
                return;
            }

            richTextBox1.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + sender + ": " + message + Environment.NewLine);
            richTextBox1.SelectionStart = richTextBox1.TextLength;
            richTextBox1.ScrollToCaret();
        }

        private void button_sendChat_Click(object sender, EventArgs e)
        {
            var message = textBox_chatInput.Text;
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (message.Length > 12000)
            {
                MessageBox.Show(this, "Please keep chat messages under 12,000 characters.", "Message too long", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                _chatSession.SendChatMessage(message);
                AppendChatMessage("You", message);
                textBox_chatInput.Clear();
            }
            catch (Exception exception)
            {
                LogActivity("Could not send chat message (" + exception.GetType().Name + ").");
                SetStatus("Could not send message: " + exception.Message);
            }
        }

        private void textBox_chatInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                button_sendChat.PerformClick();
            }
        }

        private void PairingFaulted(Exception exception)
        {
            Interlocked.Exchange(ref _signalingConnected, 0);
            LogActivity("Signaling error (" + exception.GetType().Name + ").");
            DisposeWebRtcChatSession();
            SetStatus("Signaling error: " + exception.Message);
        }

        private void DisposeWebRtcChatSession()
        {
            WebRtcChatSession session;
            lock (_chatSessionLock)
            {
                session = _chatSession;
                _chatSession = null;
            }

            if (session == null)
            {
                ChatAvailabilityChanged(false);
                return;
            }

            session.Dispose();
            session.ChatMessageReceived -= ChatMessageReceived;
            session.ChatAvailabilityChanged -= ChatAvailabilityChanged;
            session.StatusChanged -= ChatSessionStatusChanged;
            session.Faulted -= ChatSessionFaulted;
            session.IncomingFileOffered -= IncomingFileOffered;
            session.FileTransferProgressChanged -= FileTransferProgressChanged;
            session.PerformanceDiagnostic -= PerformanceDiagnosticReceived;
            ChatAvailabilityChanged(false);
        }

        private void LogActivity(string message)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            if (richTextBox_log.InvokeRequired)
            {
                richTextBox_log.BeginInvoke(new Action<string>(LogActivity), message);
                return;
            }

            richTextBox_log.AppendText("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message + Environment.NewLine);
            richTextBox_log.SelectionStart = richTextBox_log.TextLength;
            richTextBox_log.ScrollToCaret();
        }

        private void LogTransferActivity(string transferType, string fileName, bool succeeded)
        {
            if (transferType != "Upload" && transferType != "Download")
            {
                throw new ArgumentOutOfRangeException("transferType", "Transfer type must be Upload or Download.");
            }

            var safeFileName = System.IO.Path.GetFileName(fileName ?? string.Empty);
            LogActivity(transferType + (succeeded ? " completed: " : " failed: ") + safeFileName);
        }

        private void SetStatus(string text)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(SetStatus), text);
                return;
            }

            toolStripStatusLabel1.Text = text;
        }

        private void DisposePairingClient()
        {
            DisposeWebRtcChatSession();
            if (_pairingClient == null)
            {
                return;
            }

            _pairingClient.MessageReceived -= PairingMessageReceived;
            _pairingClient.Faulted -= PairingFaulted;
            if (Interlocked.Exchange(ref _signalingConnected, 0) == 1)
            {
                LogActivity("Disconnected from signaling locally.");
            }

            _pairingClient.Dispose();
            _pairingClient = null;
        }

        private static string PromptForPairingCode()
        {
            using (var dialog = new Form())
            using (var textBox = new TextBox())
            using (var label = new Label())
            using (var connectButton = new Button())
            using (var cancelButton = new Button())
            {
                dialog.Text = "Join a peer";
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.MinimizeBox = false;
                dialog.MaximizeBox = false;
                dialog.ClientSize = new System.Drawing.Size(360, 105);
                label.Text = "Enter the one-time pairing code:";
                label.AutoSize = true;
                label.Location = new System.Drawing.Point(12, 12);
                textBox.Location = new System.Drawing.Point(15, 36);
                textBox.Width = 330;
                connectButton.Text = "Join";
                connectButton.DialogResult = DialogResult.OK;
                connectButton.Location = new System.Drawing.Point(189, 68);
                cancelButton.Text = "Cancel";
                cancelButton.DialogResult = DialogResult.Cancel;
                cancelButton.Location = new System.Drawing.Point(270, 68);
                dialog.Controls.AddRange(new Control[] { label, textBox, connectButton, cancelButton });
                dialog.AcceptButton = connectButton;
                dialog.CancelButton = cancelButton;

                return dialog.ShowDialog() == DialogResult.OK ? textBox.Text : null;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            DisposePairingClient();
            toolStripButton1.Image.Dispose();
            toolStripButton_join.Image.Dispose();
            toolStripButton_copyLog.Image.Dispose();
            base.OnFormClosed(e);
        }
    }
}
