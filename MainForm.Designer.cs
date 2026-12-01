
namespace ACQ.Rapid
{
    partial class MainForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
            toolStrip1 = new System.Windows.Forms.ToolStrip();
            toolStripButton1 = new System.Windows.Forms.ToolStripButton();
            toolStripButton_join = new System.Windows.Forms.ToolStripButton();
            toolStripSeparator1 = new System.Windows.Forms.ToolStripSeparator();
            toolStripButton_performance = new System.Windows.Forms.ToolStripButton();
            toolStripButton_copyLog = new System.Windows.Forms.ToolStripButton();
            toolStripSeparator2 = new System.Windows.Forms.ToolStripSeparator();
            toolStripLabel1 = new System.Windows.Forms.ToolStripLabel();
            toolStripComboBox1 = new System.Windows.Forms.ToolStripComboBox();
            toolStripSeparator3 = new System.Windows.Forms.ToolStripSeparator();
            toolStripButton_pause = new System.Windows.Forms.ToolStripButton();
            statusStrip1 = new System.Windows.Forms.StatusStrip();
            toolStripStatusLabel1 = new System.Windows.Forms.ToolStripStatusLabel();
            listView_files = new System.Windows.Forms.ListView();
            tabControl1 = new System.Windows.Forms.TabControl();
            tabPage1 = new System.Windows.Forms.TabPage();
            tabPage2_chat = new System.Windows.Forms.TabPage();
            tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
            richTextBox1 = new System.Windows.Forms.RichTextBox();
            chatInputPanel = new System.Windows.Forms.TableLayoutPanel();
            textBox_chatInput = new System.Windows.Forms.TextBox();
            button_sendChat = new System.Windows.Forms.Button();
            tabPage3_log = new System.Windows.Forms.TabPage();
            richTextBox_log = new System.Windows.Forms.RichTextBox();
            toolStrip1.SuspendLayout();
            statusStrip1.SuspendLayout();
            tabControl1.SuspendLayout();
            tabPage1.SuspendLayout();
            tabPage2_chat.SuspendLayout();
            tableLayoutPanel1.SuspendLayout();
            chatInputPanel.SuspendLayout();
            tabPage3_log.SuspendLayout();
            SuspendLayout();
            // 
            // toolStrip1
            // 
            toolStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { toolStripButton1, toolStripButton_join, toolStripSeparator1, toolStripButton_performance, toolStripButton_copyLog, toolStripSeparator2, toolStripLabel1, toolStripComboBox1, toolStripSeparator3, toolStripButton_pause });
            toolStrip1.Location = new System.Drawing.Point(0, 0);
            toolStrip1.Name = "toolStrip1";
            toolStrip1.Size = new System.Drawing.Size(854, 25);
            toolStrip1.TabIndex = 0;
            toolStrip1.Text = "toolStrip1";
            // 
            // toolStripButton1
            // 
            toolStripButton1.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            toolStripButton1.Name = "toolStripButton1";
            toolStripButton1.Size = new System.Drawing.Size(56, 22);
            toolStripButton1.Text = "Connect";
            toolStripButton1.ToolTipText = "Create a one-time pairing code";
            toolStripButton1.Click += createPairing_Click;
            // 
            // toolStripButton_join
            // 
            toolStripButton_join.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            toolStripButton_join.Name = "toolStripButton_join";
            toolStripButton_join.Size = new System.Drawing.Size(32, 22);
            toolStripButton_join.Text = "Join";
            toolStripButton_join.ToolTipText = "Join using a pairing code";
            toolStripButton_join.Click += joinPairing_Click;
            // 
            // toolStripSeparator1
            // 
            toolStripSeparator1.Name = "toolStripSeparator1";
            toolStripSeparator1.Size = new System.Drawing.Size(6, 25);
            // 
            // toolStripButton_performance
            // 
            toolStripButton_performance.CheckOnClick = true;
            toolStripButton_performance.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            toolStripButton_performance.Name = "toolStripButton_performance";
            toolStripButton_performance.Size = new System.Drawing.Size(55, 22);
            toolStripButton_performance.Text = "Perf: Off";
            toolStripButton_performance.ToolTipText = "Toggle detailed, in-memory file-transfer performance diagnostics";
            toolStripButton_performance.Click += performanceLogging_Click;
            // 
            // toolStripButton_copyLog
            // 
            toolStripButton_copyLog.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            toolStripButton_copyLog.Name = "toolStripButton_copyLog";
            toolStripButton_copyLog.Size = new System.Drawing.Size(62, 22);
            toolStripButton_copyLog.Text = "Copy Log";
            toolStripButton_copyLog.ToolTipText = "Copy the in-memory activity log to the clipboard";
            toolStripButton_copyLog.Click += copyLog_Click;
            // 
            // toolStripSeparator2
            // 
            toolStripSeparator2.Name = "toolStripSeparator2";
            toolStripSeparator2.Size = new System.Drawing.Size(6, 25);
            // 
            // toolStripLabel1
            // 
            toolStripLabel1.Name = "toolStripLabel1";
            toolStripLabel1.Size = new System.Drawing.Size(72, 22);
            toolStripLabel1.Text = "Speed Limit:";
            // 
            // toolStripComboBox1
            // 
            toolStripComboBox1.Name = "toolStripComboBox1";
            toolStripComboBox1.Size = new System.Drawing.Size(121, 25);
            // 
            // toolStripSeparator3
            // 
            toolStripSeparator3.Name = "toolStripSeparator3";
            toolStripSeparator3.Size = new System.Drawing.Size(6, 25);
            // 
            // toolStripButton_pause
            // 
            toolStripButton_pause.Image = (System.Drawing.Image)resources.GetObject("toolStripButton_pause.Image");
            toolStripButton_pause.ImageTransparentColor = System.Drawing.Color.Magenta;
            toolStripButton_pause.Name = "toolStripButton_pause";
            toolStripButton_pause.Size = new System.Drawing.Size(58, 22);
            toolStripButton_pause.Text = "Pause";
            // 
            // statusStrip1
            // 
            statusStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { toolStripStatusLabel1 });
            statusStrip1.Location = new System.Drawing.Point(0, 377);
            statusStrip1.Name = "statusStrip1";
            statusStrip1.Padding = new System.Windows.Forms.Padding(1, 0, 20, 0);
            statusStrip1.Size = new System.Drawing.Size(854, 22);
            statusStrip1.TabIndex = 1;
            statusStrip1.Text = "statusStrip1";
            // 
            // toolStripStatusLabel1
            // 
            toolStripStatusLabel1.Name = "toolStripStatusLabel1";
            toolStripStatusLabel1.Size = new System.Drawing.Size(118, 17);
            toolStripStatusLabel1.Text = "toolStripStatusLabel1";
            // 
            // listView_files
            // 
            listView_files.Dock = System.Windows.Forms.DockStyle.Fill;
            listView_files.Location = new System.Drawing.Point(4, 3);
            listView_files.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            listView_files.Name = "listView_files";
            listView_files.Size = new System.Drawing.Size(838, 318);
            listView_files.TabIndex = 2;
            listView_files.UseCompatibleStateImageBehavior = false;
            // 
            // tabControl1
            // 
            tabControl1.Controls.Add(tabPage1);
            tabControl1.Controls.Add(tabPage2_chat);
            tabControl1.Controls.Add(tabPage3_log);
            tabControl1.Dock = System.Windows.Forms.DockStyle.Fill;
            tabControl1.Location = new System.Drawing.Point(0, 25);
            tabControl1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tabControl1.Name = "tabControl1";
            tabControl1.SelectedIndex = 0;
            tabControl1.Size = new System.Drawing.Size(854, 352);
            tabControl1.TabIndex = 3;
            // 
            // tabPage1
            // 
            tabPage1.Controls.Add(listView_files);
            tabPage1.Location = new System.Drawing.Point(4, 24);
            tabPage1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tabPage1.Name = "tabPage1";
            tabPage1.Padding = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tabPage1.Size = new System.Drawing.Size(846, 324);
            tabPage1.TabIndex = 0;
            tabPage1.Text = "Files";
            tabPage1.UseVisualStyleBackColor = true;
            // 
            // tabPage2_chat
            // 
            tabPage2_chat.Controls.Add(tableLayoutPanel1);
            tabPage2_chat.Location = new System.Drawing.Point(4, 24);
            tabPage2_chat.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tabPage2_chat.Name = "tabPage2_chat";
            tabPage2_chat.Padding = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tabPage2_chat.Size = new System.Drawing.Size(846, 324);
            tabPage2_chat.TabIndex = 1;
            tabPage2_chat.Text = "Chat";
            tabPage2_chat.UseVisualStyleBackColor = true;
            // 
            // tableLayoutPanel1
            // 
            tableLayoutPanel1.ColumnCount = 1;
            tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tableLayoutPanel1.Controls.Add(richTextBox1, 0, 0);
            tableLayoutPanel1.Controls.Add(chatInputPanel, 0, 1);
            tableLayoutPanel1.Dock = System.Windows.Forms.DockStyle.Fill;
            tableLayoutPanel1.Location = new System.Drawing.Point(4, 3);
            tableLayoutPanel1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tableLayoutPanel1.Name = "tableLayoutPanel1";
            tableLayoutPanel1.RowCount = 2;
            tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 42F));
            tableLayoutPanel1.Size = new System.Drawing.Size(838, 318);
            tableLayoutPanel1.TabIndex = 0;
            // 
            // richTextBox1
            // 
            richTextBox1.Dock = System.Windows.Forms.DockStyle.Fill;
            richTextBox1.Location = new System.Drawing.Point(4, 3);
            richTextBox1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            richTextBox1.Name = "richTextBox1";
            richTextBox1.ReadOnly = true;
            richTextBox1.Size = new System.Drawing.Size(830, 270);
            richTextBox1.TabIndex = 0;
            richTextBox1.Text = "";
            // 
            // chatInputPanel
            // 
            chatInputPanel.ColumnCount = 2;
            chatInputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            chatInputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 105F));
            chatInputPanel.Controls.Add(textBox_chatInput, 0, 0);
            chatInputPanel.Controls.Add(button_sendChat, 1, 0);
            chatInputPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            chatInputPanel.Location = new System.Drawing.Point(4, 279);
            chatInputPanel.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            chatInputPanel.Name = "chatInputPanel";
            chatInputPanel.RowCount = 1;
            chatInputPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            chatInputPanel.Size = new System.Drawing.Size(830, 36);
            chatInputPanel.TabIndex = 1;
            // 
            // textBox_chatInput
            // 
            textBox_chatInput.Dock = System.Windows.Forms.DockStyle.Fill;
            textBox_chatInput.Enabled = false;
            textBox_chatInput.Location = new System.Drawing.Point(4, 3);
            textBox_chatInput.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            textBox_chatInput.Name = "textBox_chatInput";
            textBox_chatInput.Size = new System.Drawing.Size(717, 23);
            textBox_chatInput.TabIndex = 1;
            textBox_chatInput.KeyDown += textBox_chatInput_KeyDown;
            // 
            // button_sendChat
            // 
            button_sendChat.Dock = System.Windows.Forms.DockStyle.Fill;
            button_sendChat.Enabled = false;
            button_sendChat.Location = new System.Drawing.Point(729, 3);
            button_sendChat.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            button_sendChat.Name = "button_sendChat";
            button_sendChat.Size = new System.Drawing.Size(97, 30);
            button_sendChat.TabIndex = 2;
            button_sendChat.Text = "Send";
            button_sendChat.UseVisualStyleBackColor = true;
            button_sendChat.Click += button_sendChat_Click;
            // 
            // tabPage3_log
            // 
            tabPage3_log.Controls.Add(richTextBox_log);
            tabPage3_log.Location = new System.Drawing.Point(4, 24);
            tabPage3_log.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tabPage3_log.Name = "tabPage3_log";
            tabPage3_log.Size = new System.Drawing.Size(846, 324);
            tabPage3_log.TabIndex = 2;
            tabPage3_log.Text = "Log";
            tabPage3_log.UseVisualStyleBackColor = true;
            // 
            // richTextBox_log
            // 
            richTextBox_log.Dock = System.Windows.Forms.DockStyle.Fill;
            richTextBox_log.Location = new System.Drawing.Point(0, 0);
            richTextBox_log.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            richTextBox_log.Name = "richTextBox_log";
            richTextBox_log.ReadOnly = true;
            richTextBox_log.ScrollBars = System.Windows.Forms.RichTextBoxScrollBars.Vertical;
            richTextBox_log.Size = new System.Drawing.Size(846, 324);
            richTextBox_log.TabIndex = 0;
            richTextBox_log.Text = "";
            // 
            // MainForm
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(854, 399);
            Controls.Add(tabControl1);
            Controls.Add(statusStrip1);
            Controls.Add(toolStrip1);
            Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            Name = "MainForm";
            Text = "ACQ.Rapid";
            toolStrip1.ResumeLayout(false);
            toolStrip1.PerformLayout();
            statusStrip1.ResumeLayout(false);
            statusStrip1.PerformLayout();
            tabControl1.ResumeLayout(false);
            tabPage1.ResumeLayout(false);
            tabPage2_chat.ResumeLayout(false);
            tableLayoutPanel1.ResumeLayout(false);
            chatInputPanel.ResumeLayout(false);
            chatInputPanel.PerformLayout();
            tabPage3_log.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();

        }

        #endregion

        private System.Windows.Forms.ToolStrip toolStrip1;
        private System.Windows.Forms.ToolStripButton toolStripButton1;
        private System.Windows.Forms.ToolStripButton toolStripButton_join;
        private System.Windows.Forms.ToolStripButton toolStripButton_performance;
        private System.Windows.Forms.ToolStripButton toolStripButton_copyLog;
        private System.Windows.Forms.StatusStrip statusStrip1;
        private System.Windows.Forms.ToolStripStatusLabel toolStripStatusLabel1;
        private System.Windows.Forms.ListView listView_files;
        private System.Windows.Forms.TabControl tabControl1;
        private System.Windows.Forms.TabPage tabPage1;
        private System.Windows.Forms.TabPage tabPage2_chat;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPanel1;
        private System.Windows.Forms.RichTextBox richTextBox1;
        private System.Windows.Forms.TableLayoutPanel chatInputPanel;
        private System.Windows.Forms.TextBox textBox_chatInput;
        private System.Windows.Forms.Button button_sendChat;
        private System.Windows.Forms.TabPage tabPage3_log;
        private System.Windows.Forms.RichTextBox richTextBox_log;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator1;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator2;
        private System.Windows.Forms.ToolStripLabel toolStripLabel1;
        private System.Windows.Forms.ToolStripComboBox toolStripComboBox1;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator3;
        private System.Windows.Forms.ToolStripButton toolStripButton_pause;
    }
}

