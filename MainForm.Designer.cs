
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
            this.toolStrip1 = new System.Windows.Forms.ToolStrip();
            this.toolStripButton1 = new System.Windows.Forms.ToolStripButton();
            this.toolStripButton_join = new System.Windows.Forms.ToolStripButton();
            this.statusStrip1 = new System.Windows.Forms.StatusStrip();
            this.toolStripStatusLabel1 = new System.Windows.Forms.ToolStripStatusLabel();
            this.listView_files = new System.Windows.Forms.ListView();
            this.tabControl1 = new System.Windows.Forms.TabControl();
            this.tabPage1 = new System.Windows.Forms.TabPage();
            this.tabPage2_chat = new System.Windows.Forms.TabPage();
            this.tableLayoutPanel1 = new System.Windows.Forms.TableLayoutPanel();
            this.richTextBox1 = new System.Windows.Forms.RichTextBox();
            this.chatInputPanel = new System.Windows.Forms.TableLayoutPanel();
            this.textBox_chatInput = new System.Windows.Forms.TextBox();
            this.button_sendChat = new System.Windows.Forms.Button();
            this.tabPage3_log = new System.Windows.Forms.TabPage();
            this.richTextBox_log = new System.Windows.Forms.RichTextBox();
            this.toolStrip1.SuspendLayout();
            this.statusStrip1.SuspendLayout();
            this.tabControl1.SuspendLayout();
            this.tabPage1.SuspendLayout();
            this.tabPage2_chat.SuspendLayout();
            this.tableLayoutPanel1.SuspendLayout();
            this.chatInputPanel.SuspendLayout();
            this.tabPage3_log.SuspendLayout();
            this.SuspendLayout();
            // 
            // toolStrip1
            // 
            this.toolStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.toolStripButton1,
            this.toolStripButton_join});
            this.toolStrip1.Location = new System.Drawing.Point(0, 0);
            this.toolStrip1.Name = "toolStrip1";
            this.toolStrip1.Size = new System.Drawing.Size(732, 25);
            this.toolStrip1.TabIndex = 0;
            this.toolStrip1.Text = "toolStrip1";
            // 
            // toolStripButton1
            // 
            this.toolStripButton1.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            this.toolStripButton1.Name = "toolStripButton1";
            this.toolStripButton1.Size = new System.Drawing.Size(56, 22);
            this.toolStripButton1.Text = "Connect";
            this.toolStripButton1.ToolTipText = "Create a one-time pairing code";
            this.toolStripButton1.Click += new System.EventHandler(this.createPairing_Click);
            // 
            // toolStripButton_join
            // 
            this.toolStripButton_join.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            this.toolStripButton_join.Name = "toolStripButton_join";
            this.toolStripButton_join.Size = new System.Drawing.Size(32, 22);
            this.toolStripButton_join.Text = "Join";
            this.toolStripButton_join.ToolTipText = "Join using a pairing code";
            this.toolStripButton_join.Click += new System.EventHandler(this.joinPairing_Click);
            // 
            // statusStrip1
            // 
            this.statusStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.toolStripStatusLabel1});
            this.statusStrip1.Location = new System.Drawing.Point(0, 324);
            this.statusStrip1.Name = "statusStrip1";
            this.statusStrip1.Size = new System.Drawing.Size(732, 22);
            this.statusStrip1.TabIndex = 1;
            this.statusStrip1.Text = "statusStrip1";
            // 
            // toolStripStatusLabel1
            // 
            this.toolStripStatusLabel1.Name = "toolStripStatusLabel1";
            this.toolStripStatusLabel1.Size = new System.Drawing.Size(118, 17);
            this.toolStripStatusLabel1.Text = "toolStripStatusLabel1";
            // 
            // listView_files
            // 
            this.listView_files.Dock = System.Windows.Forms.DockStyle.Fill;
            this.listView_files.HideSelection = false;
            this.listView_files.Location = new System.Drawing.Point(3, 3);
            this.listView_files.Name = "listView_files";
            this.listView_files.Size = new System.Drawing.Size(718, 267);
            this.listView_files.TabIndex = 2;
            this.listView_files.UseCompatibleStateImageBehavior = false;
            // 
            // tabControl1
            // 
            this.tabControl1.Controls.Add(this.tabPage1);
            this.tabControl1.Controls.Add(this.tabPage2_chat);
            this.tabControl1.Controls.Add(this.tabPage3_log);
            this.tabControl1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tabControl1.Location = new System.Drawing.Point(0, 25);
            this.tabControl1.Name = "tabControl1";
            this.tabControl1.SelectedIndex = 0;
            this.tabControl1.Size = new System.Drawing.Size(732, 299);
            this.tabControl1.TabIndex = 3;
            // 
            // tabPage1
            // 
            this.tabPage1.Controls.Add(this.listView_files);
            this.tabPage1.Location = new System.Drawing.Point(4, 22);
            this.tabPage1.Name = "tabPage1";
            this.tabPage1.Padding = new System.Windows.Forms.Padding(3);
            this.tabPage1.Size = new System.Drawing.Size(724, 273);
            this.tabPage1.TabIndex = 0;
            this.tabPage1.Text = "Files";
            this.tabPage1.UseVisualStyleBackColor = true;
            // 
            // tabPage2_chat
            // 
            this.tabPage2_chat.Controls.Add(this.tableLayoutPanel1);
            this.tabPage2_chat.Location = new System.Drawing.Point(4, 22);
            this.tabPage2_chat.Name = "tabPage2_chat";
            this.tabPage2_chat.Padding = new System.Windows.Forms.Padding(3);
            this.tabPage2_chat.Size = new System.Drawing.Size(724, 273);
            this.tabPage2_chat.TabIndex = 1;
            this.tabPage2_chat.Text = "Chat";
            this.tabPage2_chat.UseVisualStyleBackColor = true;
            // 
            // tableLayoutPanel1
            // 
            this.tableLayoutPanel1.ColumnCount = 1;
            this.tableLayoutPanel1.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel1.Controls.Add(this.richTextBox1, 0, 0);
            this.tableLayoutPanel1.Controls.Add(this.chatInputPanel, 0, 1);
            this.tableLayoutPanel1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tableLayoutPanel1.Location = new System.Drawing.Point(3, 3);
            this.tableLayoutPanel1.Name = "tableLayoutPanel1";
            this.tableLayoutPanel1.RowCount = 2;
            this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPanel1.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 36F));
            this.tableLayoutPanel1.Size = new System.Drawing.Size(718, 267);
            this.tableLayoutPanel1.TabIndex = 0;
            // 
            // richTextBox1
            // 
            this.richTextBox1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.richTextBox1.Location = new System.Drawing.Point(3, 3);
            this.richTextBox1.Name = "richTextBox1";
            this.richTextBox1.ReadOnly = true;
            this.richTextBox1.Size = new System.Drawing.Size(712, 225);
            this.richTextBox1.TabIndex = 0;
            this.richTextBox1.Text = "";
            // 
            // chatInputPanel
            // 
            this.chatInputPanel.ColumnCount = 2;
            this.chatInputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.chatInputPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 90F));
            this.chatInputPanel.Controls.Add(this.textBox_chatInput, 0, 0);
            this.chatInputPanel.Controls.Add(this.button_sendChat, 1, 0);
            this.chatInputPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.chatInputPanel.Location = new System.Drawing.Point(3, 234);
            this.chatInputPanel.Name = "chatInputPanel";
            this.chatInputPanel.RowCount = 1;
            this.chatInputPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.chatInputPanel.Size = new System.Drawing.Size(712, 30);
            this.chatInputPanel.TabIndex = 1;
            // 
            // textBox_chatInput
            // 
            this.textBox_chatInput.Dock = System.Windows.Forms.DockStyle.Fill;
            this.textBox_chatInput.Enabled = false;
            this.textBox_chatInput.Name = "textBox_chatInput";
            this.textBox_chatInput.TabIndex = 1;
            this.textBox_chatInput.KeyDown += new System.Windows.Forms.KeyEventHandler(this.textBox_chatInput_KeyDown);
            // 
            // button_sendChat
            // 
            this.button_sendChat.Dock = System.Windows.Forms.DockStyle.Fill;
            this.button_sendChat.Enabled = false;
            this.button_sendChat.Name = "button_sendChat";
            this.button_sendChat.TabIndex = 2;
            this.button_sendChat.Text = "Send";
            this.button_sendChat.UseVisualStyleBackColor = true;
            this.button_sendChat.Click += new System.EventHandler(this.button_sendChat_Click);
            // 
            // tabPage3_log
            // 
            this.tabPage3_log.Controls.Add(this.richTextBox_log);
            this.tabPage3_log.Location = new System.Drawing.Point(4, 22);
            this.tabPage3_log.Name = "tabPage3_log";
            this.tabPage3_log.Size = new System.Drawing.Size(724, 273);
            this.tabPage3_log.TabIndex = 2;
            this.tabPage3_log.Text = "Log";
            this.tabPage3_log.UseVisualStyleBackColor = true;
            // 
            // richTextBox_log
            // 
            this.richTextBox_log.Dock = System.Windows.Forms.DockStyle.Fill;
            this.richTextBox_log.Location = new System.Drawing.Point(0, 0);
            this.richTextBox_log.Name = "richTextBox_log";
            this.richTextBox_log.ReadOnly = true;
            this.richTextBox_log.ScrollBars = System.Windows.Forms.RichTextBoxScrollBars.Vertical;
            this.richTextBox_log.Size = new System.Drawing.Size(724, 273);
            this.richTextBox_log.TabIndex = 0;
            this.richTextBox_log.Text = "";
            // 
            // MainForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(732, 346);
            this.Controls.Add(this.tabControl1);
            this.Controls.Add(this.statusStrip1);
            this.Controls.Add(this.toolStrip1);
            this.Name = "MainForm";
            this.Text = "ACQ.Rapid";
            this.toolStrip1.ResumeLayout(false);
            this.toolStrip1.PerformLayout();
            this.statusStrip1.ResumeLayout(false);
            this.statusStrip1.PerformLayout();
            this.tabControl1.ResumeLayout(false);
            this.tabPage1.ResumeLayout(false);
            this.tabPage2_chat.ResumeLayout(false);
            this.tableLayoutPanel1.ResumeLayout(false);
            this.chatInputPanel.ResumeLayout(false);
            this.chatInputPanel.PerformLayout();
            this.tabPage3_log.ResumeLayout(false);
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.ToolStrip toolStrip1;
        private System.Windows.Forms.ToolStripButton toolStripButton1;
        private System.Windows.Forms.ToolStripButton toolStripButton_join;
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
    }
}

