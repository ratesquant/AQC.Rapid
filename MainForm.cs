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
        private ToolStripButton _transferPauseButton;
        private string _transferPauseIconAction;
        private Color _fileListDefaultBackColor;
        private int _signalingConnected;
        private bool _pairingInProgress;

        public MainForm()
        {
            InitializeComponent();
            var assemblyVersion = typeof(MainForm).Assembly.GetName().Version;
            Text = "ACQ.Rapid " + assemblyVersion.Major + "." + assemblyVersion.Minor;
            InitializeToolbarIcons();
            InitializeTransferPauseButton();
            InitializeUploadSpeedLimit();
            InitializeFileList();
            richTextBox_log.ReadOnly = true;
            richTextBox1.ReadOnly = true;
            textBox_chatInput.Enabled = false;
            button_sendChat.Enabled = false;
            toolStripStatusLabel1.Text = "Not connected";
            Shown += (sender, args) =>
            {
                LogActivity("Application started.");
                LogActivity("Initial transfer settings: upload limit=" + GetSelectedUploadSpeedLimitMbps() + " Mbit/s (0 means unlimited); in-flight window=" + ConnectionParameters.MaximumBufferedFileMiB + " MiB.");
            };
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
                else if (action == "stop")
                {
                    graphics.FillRectangle(brush, 4, 4, 8, 8);
                }
                else if (action == "play")
                {
                    graphics.FillPolygon(brush, new[]
                    {
                        new Point(5, 3),
                        new Point(13, 8),
                        new Point(5, 13)
                    });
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

        private void InitializeUploadSpeedLimit()
        {
            toolStripLabel1.Text = "Upload limit (Mbit/s):";
            toolStripComboBox1.DropDownStyle = ComboBoxStyle.DropDownList;
            toolStripComboBox1.AutoSize = false;
            toolStripComboBox1.Width = 105;
            toolStripComboBox1.Items.Clear();
            toolStripComboBox1.Items.AddRange(new object[]
            {
                "0 - Unlimited",
                "10 Mbit/s",
                "25 Mbit/s",
                "50 Mbit/s",
                "75 Mbit/s",
                "100 Mbit/s"
            });
            toolStripComboBox1.SelectedIndex = 0;
            toolStripComboBox1.SelectedIndexChanged += uploadSpeedLimit_SelectedIndexChanged;
        }

        private int GetSelectedUploadSpeedLimitMbps()
        {
            var selected = toolStripComboBox1.SelectedItem as string;
            if (string.IsNullOrEmpty(selected))
            {
                return 0;
            }

            var separator = selected.IndexOf(' ');
            var value = separator < 0 ? selected : selected.Substring(0, separator);
            int limitMbps;
            return int.TryParse(value, out limitMbps) ? limitMbps : 0;
        }

        private void uploadSpeedLimit_SelectedIndexChanged(object sender, EventArgs e)
        {
            var limitMbps = GetSelectedUploadSpeedLimitMbps();
            if (_chatSession != null)
            {
                _chatSession.SetUploadSpeedLimitMbps(limitMbps);
            }

            LogActivity(limitMbps == 0
                ? "Upload speed limit set to unlimited."
                : "Upload speed limit set to " + limitMbps + " Mbit/s.");
        }

        private void InitializeTransferPauseButton()
        {
            var pauseButtons = toolStrip1.Items.Find("toolStripButton_pause", false);
            foreach (var button in pauseButtons)
            {
                _transferPauseButton = button as ToolStripButton;
                if (_transferPauseButton != null)
                {
                    break;
                }
            }

            if (_transferPauseButton == null)
            {
                _transferPauseButton = new ToolStripButton
                {
                    Name = "toolStripButton_pause"
                };
                toolStrip1.Items.Add(_transferPauseButton);
            }

            _transferPauseButton.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            _transferPauseButton.Text = "Pause";
            _transferPauseButton.ToolTipText = "Pause all active file transfers";
            _transferPauseIconAction = "stop";
            _transferPauseButton.Image = ReplaceToolbarIcon(_transferPauseButton.Image, _transferPauseIconAction);
            _transferPauseButton.Enabled = false;
            _transferPauseButton.Click += transferPause_Click;
        }

        private async void createPairing_Click(object sender, EventArgs e)
        {
            if (DisconnectIfSessionIsActive() || _pairingInProgress)
            {
                return;
            }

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
            if (DisconnectIfSessionIsActive() || _pairingInProgress)
            {
                return;
            }

            var code = PromptForPairingCode();
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            await StartPairingAsync(code.Trim(), false);
        }

        private async Task StartPairingAsync(string code, bool isHost)
        {
            if (_pairingInProgress || Interlocked.CompareExchange(ref _signalingConnected, 0, 0) == 1)
            {
                return;
            }

            _pairingInProgress = true;
            UpdatePairingButtons();
            PairingClient client = null;
            try
            {
                DisposePairingClient();
                LogActivity(isHost ? "Connecting to signaling as code creator..." : "Connecting to signaling with a pairing code...");
                client = new PairingClient();
                _pairingClient = client;
                client.MessageReceived += PairingMessageReceived;
                client.Faulted += PairingFaulted;

                await client.ConnectAsync(code, isHost, CancellationToken.None);
                Interlocked.Exchange(ref _signalingConnected, 1);
                UpdatePairingButtons();
                LogActivity("Connected to signaling; waiting for peer.");
                SetStatus(isHost ? "Waiting for the other person to join..." : "Connected to signaling; waiting for peer...");
            }
            catch (Exception exception)
            {
                LogActivity("Connection failed: " + DescribeConnectionFailure(exception, code));
                if (client != null && ReferenceEquals(_pairingClient, client))
                {
                    DisposePairingClient();
                }

                MessageBox.Show(this, exception.Message, "Could not connect", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _pairingInProgress = false;
                UpdatePairingButtons();
            }
        }

        private bool DisconnectIfSessionIsActive()
        {
            if (Interlocked.CompareExchange(ref _signalingConnected, 0, 0) != 1)
            {
                return false;
            }

            var result = MessageBox.Show(this,
                "Are you sure you want to disconnect?",
                "Disconnect",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (result == DialogResult.Yes)
            {
                DisposePairingClient();
                SetStatus("Disconnected.");
            }

            return true;
        }

        private void UpdatePairingButtons()
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(UpdatePairingButtons));
                return;
            }

            var connected = Interlocked.CompareExchange(ref _signalingConnected, 0, 0) == 1;
            var text = connected ? "Disconnect" : "Connect";
            var toolTip = connected ? "Disconnect from the current peer" : "Create a one-time pairing code";
            if (toolStripButton1.Text != text)
            {
                toolStripButton1.Image = ReplaceToolbarIcon(toolStripButton1.Image, connected ? "stop" : "connect");
                toolStripButton1.Text = text;
                toolStripButton1.ToolTipText = toolTip;
            }

            var joinText = connected ? "Disconnect" : "Join";
            var joinToolTip = connected ? "Disconnect from the current peer" : "Join using a pairing code";
            if (toolStripButton_join.Text != joinText)
            {
                toolStripButton_join.Image = ReplaceToolbarIcon(toolStripButton_join.Image, connected ? "stop" : "join");
                toolStripButton_join.Text = joinText;
                toolStripButton_join.ToolTipText = joinToolTip;
            }

            toolStripButton1.Enabled = !_pairingInProgress;
            toolStripButton_join.Enabled = !_pairingInProgress;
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
                UpdatePairingButtons();
                LogActivity("Peer connected to signaling.");
                StartWebRtcChat(message.Type == "peer-joined");
                SetStatus("Peer connected to signaling; negotiating direct WebRTC connection.");
            }
            else if (message.Type == "peer-left")
            {
                if (KeepDirectConnectionWithoutSignaling())
                {
                    return;
                }

                LogActivity("Peer disconnected from signaling.");
                DisposeWebRtcChatSession();
                SetStatus("Peer disconnected.");
            }
            else if (message.Type == "closed")
            {
                if (KeepDirectConnectionWithoutSignaling())
                {
                    return;
                }

                Interlocked.Exchange(ref _signalingConnected, 0);
                UpdatePairingButtons();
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

        // Signaling is only needed to connect, and the Worker closes it after 15 idle minutes. Once the direct
        // connection is open, its own state decides when the session ends (see ChatSessionConnectionEnded).
        private bool KeepDirectConnectionWithoutSignaling()
        {
            var session = _chatSession;
            if (session == null || !session.IsDirectConnectionOpen)
            {
                return false;
            }

            LogActivity("Signaling ended; the direct connection stays open.");
            return true;
        }

        private void ChatSessionConnectionEnded(WebRtcChatSession session)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            BeginInvoke(new Action(() =>
            {
                if (!ReferenceEquals(_chatSession, session))
                {
                    return;
                }

                LogActivity("The direct connection to the peer ended.");
                DisposePairingClient();
                SetStatus("Peer disconnected.");
            }));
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
            session.ConnectionEnded += () => ChatSessionConnectionEnded(session);
            session.StatusChanged += ChatSessionStatusChanged;
            session.Faulted += ChatSessionFaulted;
            session.IncomingFileOffered += IncomingFileOffered;
            session.FileTransferProgressChanged += FileTransferProgressChanged;
            session.PerformanceDiagnostic += PerformanceDiagnosticReceived;
            session.SetPerformanceLogging(toolStripButton_performance.Checked);
            session.SetUploadSpeedLimitMbps(GetSelectedUploadSpeedLimitMbps());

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
            listView_files.Columns.Add("Current Speed", 95);
            listView_files.Columns.Add("Overall Speed", 95);
            listView_files.Columns.Add("Total Time", 90);
            listView_files.Columns.Add("ETA", 85);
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

            var session = _chatSession;
            var queuedTransfers = new List<Task>();
            foreach (var path in paths)
            {
                queuedTransfers.Add(SendDroppedFileAsync(session, path));
            }

            await Task.WhenAll(queuedTransfers);
        }

        private async Task SendDroppedFileAsync(WebRtcChatSession session, string path)
        {
            try
            {
                await session.SendFileAsync(path);
            }
            catch (Exception exception)
            {
                LogActivity("File upload failed (" + exception.GetType().Name + "): " + exception.Message);
                if (!(exception is OperationCanceledException))
                {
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

                var answer = ShowIncomingFileApprovalDialog(e.FileName, e.FileSize);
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

        private DialogResult ShowIncomingFileApprovalDialog(string fileName, long fileSize)
        {
            using (var dialog = new Form())
            using (var messageLabel = new Label())
            using (var acceptButton = new Button())
            using (var rejectButton = new Button())
            {
                dialog.Text = "Incoming file";
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.MinimizeBox = false;
                dialog.MaximizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.ClientSize = new Size(420, 170);

                messageLabel.AutoSize = false;
                messageLabel.Location = new Point(16, 16);
                messageLabel.Size = new Size(388, 95);
                messageLabel.Text = "The peer wants to send this file:\r\n\r\n" + fileName + "\r\n" + FormatFileSize(fileSize) + "\r\n\r\nAccept and save it to your Downloads folder?";

                acceptButton.Text = "Accept";
                acceptButton.DialogResult = DialogResult.Yes;
                acceptButton.Location = new Point(230, 128);
                acceptButton.Size = new Size(82, 28);

                rejectButton.Text = "Reject";
                rejectButton.DialogResult = DialogResult.No;
                rejectButton.Location = new Point(322, 128);
                rejectButton.Size = new Size(82, 28);

                dialog.Controls.AddRange(new Control[] { messageLabel, acceptButton, rejectButton });
                dialog.AcceptButton = acceptButton;
                dialog.CancelButton = rejectButton;
                return dialog.ShowDialog(this);
            }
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
                for (var index = 0; index < 7; index++)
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
            var overallSpeed = e.ActiveElapsed.TotalSeconds > 0
                ? e.TransferredBytes / e.ActiveElapsed.TotalSeconds
                : 0;
            item.SubItems[4].Text = overallSpeed > 0 ? FormatFileSize((long)overallSpeed) + "/s" : "--";
            item.SubItems[5].Text = FormatElapsed(e.ActiveElapsed);
            var remainingBytes = Math.Max(0, e.TotalBytes - e.TransferredBytes);
            item.SubItems[6].Text = overallSpeed > 0 && e.Status != "Complete"
                ? FormatElapsed(TimeSpan.FromSeconds(remainingBytes / overallSpeed))
                : "--";
            item.SubItems[7].Text = e.Status;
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

            UpdateTransferPauseButton();
        }

        private void UpdateTransferPauseButton()
        {
            if (_transferPauseButton == null)
            {
                return;
            }

            var activeRows = _fileTransferRows.Values
                .Where(row => row.SubItems.Count > 7 &&
                    (row.SubItems[7].Text == "Uploading" || row.SubItems[7].Text == "Downloading" || row.SubItems[7].Text == "Paused"))
                .ToList();
            _transferPauseButton.Enabled = activeRows.Count > 0;
            var allPaused = activeRows.Count > 0 && activeRows.All(row => row.SubItems[7].Text == "Paused");
            var iconAction = allPaused ? "play" : "stop";
            _transferPauseButton.Text = allPaused ? "Resume" : "Pause";
            _transferPauseButton.ToolTipText = allPaused ? "Resume all paused file transfers" : "Pause all active file transfers";
            if (_transferPauseIconAction != iconAction)
            {
                _transferPauseButton.Image = ReplaceToolbarIcon(_transferPauseButton.Image, iconAction);
                _transferPauseIconAction = iconAction;
            }
        }

        private static Image ReplaceToolbarIcon(Image oldImage, string action)
        {
            if (oldImage != null)
            {
                oldImage.Dispose();
            }

            return CreateToolbarIcon(action);
        }

        private void transferPause_Click(object sender, EventArgs e)
        {
            if (_chatSession == null || _transferPauseButton == null || !_transferPauseButton.Enabled)
            {
                return;
            }

            var pause = _transferPauseButton.Text != "Resume";
            try
            {
                _chatSession.SetFileTransfersPaused(pause);
                LogActivity(pause ? "Paused active file transfers." : "Resumed paused file transfers.");
            }
            catch (Exception exception)
            {
                LogActivity("Could not change file-transfer pause state (" + exception.GetType().Name + "): " + exception.Message);
                MessageBox.Show(this, exception.Message, "Could not pause or resume transfer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string FormatElapsed(TimeSpan elapsed)
        {
            var totalHours = (long)Math.Floor(Math.Max(0, elapsed.TotalHours));
            return string.Format("{0}:{1:D2}:{2:D2}", totalHours, elapsed.Minutes, elapsed.Seconds);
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
            var path = item == null || item.SubItems[7].Text != "Complete" ? null : item.Tag as string;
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
            if (KeepDirectConnectionWithoutSignaling())
            {
                return;
            }

            Interlocked.Exchange(ref _signalingConnected, 0);
            UpdatePairingButtons();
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
            var client = _pairingClient;
            _pairingClient = null;
            if (Interlocked.Exchange(ref _signalingConnected, 0) == 1)
            {
                LogActivity("Disconnected from signaling locally.");
            }

            UpdatePairingButtons();
            if (client == null)
            {
                return;
            }

            client.MessageReceived -= PairingMessageReceived;
            client.Faulted -= PairingFaulted;
            client.Dispose();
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
            if (_transferPauseButton != null && _transferPauseButton.Image != null)
            {
                _transferPauseButton.Image.Dispose();
            }

            base.OnFormClosed(e);
        }
    }
}
