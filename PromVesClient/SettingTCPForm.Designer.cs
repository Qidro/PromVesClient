namespace PromVesClient
{
    partial class SettingTCPForm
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
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(SettingTCPForm));
            groupBox1 = new GroupBox();
            IPtextBox = new TextBox();
            label1 = new Label();
            btnSaveSettingTCP = new Button();
            groupBox1.SuspendLayout();
            SuspendLayout();
            // 
            // groupBox1
            // 
            groupBox1.Controls.Add(IPtextBox);
            groupBox1.Controls.Add(label1);
            groupBox1.Location = new Point(12, 12);
            groupBox1.Name = "groupBox1";
            groupBox1.Size = new Size(297, 155);
            groupBox1.TabIndex = 1;
            groupBox1.TabStop = false;
            groupBox1.Text = "Подключение";
            groupBox1.Enter += groupBox1_Enter;
            // 
            // IPtextBox
            // 
            IPtextBox.Font = new Font("Segoe UI", 11.25F, FontStyle.Regular, GraphicsUnit.Point, 204);
            IPtextBox.Location = new Point(110, 25);
            IPtextBox.Multiline = true;
            IPtextBox.Name = "IPtextBox";
            IPtextBox.Size = new Size(181, 29);
            IPtextBox.TabIndex = 13;
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point, 204);
            label1.Location = new Point(7, 30);
            label1.Name = "label1";
            label1.Size = new Size(97, 17);
            label1.TabIndex = 12;
            label1.Text = "IP компьютера";
            label1.Click += label1_Click;
            // 
            // btnSaveSettingTCP
            // 
            btnSaveSettingTCP.Font = new Font("Segoe UI", 11.25F, FontStyle.Regular, GraphicsUnit.Point, 204);
            btnSaveSettingTCP.Location = new Point(12, 173);
            btnSaveSettingTCP.Name = "btnSaveSettingTCP";
            btnSaveSettingTCP.Size = new Size(297, 46);
            btnSaveSettingTCP.TabIndex = 2;
            btnSaveSettingTCP.Text = "Сохранить настройки";
            btnSaveSettingTCP.UseVisualStyleBackColor = true;
            btnSaveSettingTCP.Click += btnSaveSettingTCP_Click;
            // 
            // SettingTCPForm
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(328, 244);
            Controls.Add(btnSaveSettingTCP);
            Controls.Add(groupBox1);
            Icon = (Icon)resources.GetObject("$this.Icon");
            Name = "SettingTCPForm";
            Text = "Настройка TCP/IP";
            Load += SettingTCPForm_Load;
            groupBox1.ResumeLayout(false);
            groupBox1.PerformLayout();
            ResumeLayout(false);
        }

        #endregion

        private GroupBox groupBox1;
        private Label label1;
        private TextBox IPtextBox;
        private Button btnSaveSettingTCP;
    }
}