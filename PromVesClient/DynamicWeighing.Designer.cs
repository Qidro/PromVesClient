namespace PromVesClient
{
    partial class DynamicWeighing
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
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(DynamicWeighing));
            btnWeighing = new Button();
            lblConnectServer = new Label();
            dataGridViewReceipts = new DataGridView();
            button1 = new Button();
            VagonNumber = new DataGridViewComboBoxColumn();
            StartTimeColumn = new DataGridViewTextBoxColumn();
            EndTimeColumn = new DataGridViewTextBoxColumn();
            TotalWeightColumn = new DataGridViewTextBoxColumn();
            ((System.ComponentModel.ISupportInitialize)dataGridViewReceipts).BeginInit();
            SuspendLayout();
            // 
            // btnWeighing
            // 
            btnWeighing.Font = new Font("Microsoft Sans Serif", 9.75F, FontStyle.Regular, GraphicsUnit.Point, 204);
            btnWeighing.Location = new Point(288, 12);
            btnWeighing.Name = "btnWeighing";
            btnWeighing.Size = new Size(248, 43);
            btnWeighing.TabIndex = 24;
            btnWeighing.Text = "Начать взвешивание";
            btnWeighing.UseVisualStyleBackColor = true;
            btnWeighing.Click += btnWeighing_Click;
            // 
            // lblConnectServer
            // 
            lblConnectServer.AutoSize = true;
            lblConnectServer.BackColor = Color.Red;
            lblConnectServer.Font = new Font("Segoe UI", 12F, FontStyle.Regular, GraphicsUnit.Point, 204);
            lblConnectServer.Location = new Point(39, 21);
            lblConnectServer.Name = "lblConnectServer";
            lblConnectServer.Size = new Size(182, 21);
            lblConnectServer.TabIndex = 27;
            lblConnectServer.Text = "Соединение с сервером";
            // 
            // dataGridViewReceipts
            // 
            dataGridViewReceipts.AllowUserToOrderColumns = true;
            dataGridViewReceipts.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dataGridViewReceipts.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dataGridViewReceipts.Columns.AddRange(new DataGridViewColumn[] { VagonNumber, StartTimeColumn, EndTimeColumn, TotalWeightColumn });
            dataGridViewReceipts.Location = new Point(28, 70);
            dataGridViewReceipts.Name = "dataGridViewReceipts";
            dataGridViewReceipts.Size = new Size(1041, 419);
            dataGridViewReceipts.TabIndex = 25;
            dataGridViewReceipts.CellContentClick += dataGridViewReceipts_CellContentClick;
            // 
            // button1
            // 
            button1.Font = new Font("Microsoft Sans Serif", 9.75F, FontStyle.Regular, GraphicsUnit.Point, 204);
            button1.Location = new Point(288, 495);
            button1.Name = "button1";
            button1.Size = new Size(248, 43);
            button1.TabIndex = 26;
            button1.Text = "Сохранить взвешивание";
            button1.UseVisualStyleBackColor = true;
            // 
            // VagonNumber
            // 
            VagonNumber.DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox;
            VagonNumber.HeaderText = "Номер вагона";
            VagonNumber.Name = "VagonNumber";
            VagonNumber.Resizable = DataGridViewTriState.True;
            // 
            // StartTimeColumn
            // 
            StartTimeColumn.HeaderText = "Начало";
            StartTimeColumn.Name = "StartTimeColumn";
            // 
            // EndTimeColumn
            // 
            EndTimeColumn.HeaderText = "Окончание";
            EndTimeColumn.Name = "EndTimeColumn";
            // 
            // TotalWeightColumn
            // 
            TotalWeightColumn.HeaderText = "Общий вес";
            TotalWeightColumn.Name = "TotalWeightColumn";
            // 
            // DynamicWeighing
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1096, 579);
            Controls.Add(button1);
            Controls.Add(dataGridViewReceipts);
            Controls.Add(lblConnectServer);
            Controls.Add(btnWeighing);
            Icon = (Icon)resources.GetObject("$this.Icon");
            Name = "DynamicWeighing";
            Text = "Динамическое взвешивание";
            Load += DynamicWeighing_Load;
            ((System.ComponentModel.ISupportInitialize)dataGridViewReceipts).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private Button btnWeighing;
        private Label lblConnectServer;
        private DataGridView dataGridViewReceipts;
        private Button button1;
        private DataGridViewComboBoxColumn VagonNumber;
        private DataGridViewTextBoxColumn StartTimeColumn;
        private DataGridViewTextBoxColumn EndTimeColumn;
        private DataGridViewTextBoxColumn TotalWeightColumn;
    }
}