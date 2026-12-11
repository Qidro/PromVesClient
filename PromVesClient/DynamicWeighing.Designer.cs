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
            dataDynamicTable = new DataGridView();
            VagonNumber = new DataGridViewComboBoxColumn();
            TotalWeightColumn = new DataGridViewTextBoxColumn();
            TypeWeighing = new DataGridViewComboBoxColumn();
            StartTimeColumn = new DataGridViewTextBoxColumn();
            EndTimeColumn = new DataGridViewTextBoxColumn();
            InvoiceWeighing = new DataGridViewTextBoxColumn();
            InvoiceDateTime = new DataGridViewTextBoxColumn();
            InvoiceNumber = new DataGridViewTextBoxColumn();
            Cargo = new DataGridViewTextBoxColumn();
            Consignee = new DataGridViewTextBoxColumn();
            Shipper = new DataGridViewTextBoxColumn();
            btnSaveDynamicWeighing = new Button();
            ((System.ComponentModel.ISupportInitialize)dataDynamicTable).BeginInit();
            SuspendLayout();
            // 
            // btnWeighing
            // 
            btnWeighing.Font = new Font("Microsoft Sans Serif", 9.75F, FontStyle.Regular, GraphicsUnit.Point, 204);
            btnWeighing.Location = new Point(288, 12);
            btnWeighing.Name = "btnWeighing";
            btnWeighing.Size = new Size(275, 43);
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
            // dataDynamicTable
            // 
            dataDynamicTable.AllowUserToAddRows = false;
            dataDynamicTable.AllowUserToOrderColumns = true;
            dataDynamicTable.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dataDynamicTable.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dataDynamicTable.Columns.AddRange(new DataGridViewColumn[] { VagonNumber, TotalWeightColumn, TypeWeighing, StartTimeColumn, EndTimeColumn, InvoiceWeighing, InvoiceDateTime, InvoiceNumber, Cargo, Consignee, Shipper });
            dataDynamicTable.Location = new Point(28, 70);
            dataDynamicTable.Name = "dataDynamicTable";
            dataDynamicTable.Size = new Size(1299, 454);
            dataDynamicTable.TabIndex = 25;
            dataDynamicTable.CellContentClick += dataGridViewReceipts_CellContentClick;
            // 
            // VagonNumber
            // 
            VagonNumber.DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox;
            VagonNumber.HeaderText = "Номер вагона";
            VagonNumber.Name = "VagonNumber";
            VagonNumber.Resizable = DataGridViewTriState.True;
            // 
            // TotalWeightColumn
            // 
            TotalWeightColumn.HeaderText = "Общий вес";
            TotalWeightColumn.Name = "TotalWeightColumn";
            TotalWeightColumn.ReadOnly = true;
            // 
            // TypeWeighing
            // 
            TypeWeighing.HeaderText = "Тип взвешивания";
            TypeWeighing.Items.AddRange(new object[] { "Тара", "Брутто" });
            TypeWeighing.Name = "TypeWeighing";
            // 
            // StartTimeColumn
            // 
            StartTimeColumn.HeaderText = "Начало";
            StartTimeColumn.Name = "StartTimeColumn";
            StartTimeColumn.ReadOnly = true;
            // 
            // EndTimeColumn
            // 
            EndTimeColumn.HeaderText = "Окончание";
            EndTimeColumn.Name = "EndTimeColumn";
            EndTimeColumn.ReadOnly = true;
            // 
            // InvoiceWeighing
            // 
            InvoiceWeighing.HeaderText = "Вес по накладной";
            InvoiceWeighing.Name = "InvoiceWeighing";
            // 
            // InvoiceDateTime
            // 
            InvoiceDateTime.HeaderText = "Дата накладной";
            InvoiceDateTime.Name = "InvoiceDateTime";
            // 
            // InvoiceNumber
            // 
            InvoiceNumber.HeaderText = "Номер накладной";
            InvoiceNumber.Name = "InvoiceNumber";
            // 
            // Cargo
            // 
            Cargo.HeaderText = "Груз";
            Cargo.Name = "Cargo";
            // 
            // Consignee
            // 
            Consignee.HeaderText = "Грузополучатель";
            Consignee.Name = "Consignee";
            // 
            // Shipper
            // 
            Shipper.HeaderText = "Грузоотправитель";
            Shipper.Name = "Shipper";
            // 
            // btnSaveDynamicWeighing
            // 
            btnSaveDynamicWeighing.Font = new Font("Microsoft Sans Serif", 9.75F, FontStyle.Regular, GraphicsUnit.Point, 204);
            btnSaveDynamicWeighing.Location = new Point(288, 530);
            btnSaveDynamicWeighing.Name = "btnSaveDynamicWeighing";
            btnSaveDynamicWeighing.Size = new Size(275, 43);
            btnSaveDynamicWeighing.TabIndex = 26;
            btnSaveDynamicWeighing.Text = "Сохранить взвешивание";
            btnSaveDynamicWeighing.UseVisualStyleBackColor = true;
            btnSaveDynamicWeighing.Click += btnSaveDynamicWeighing_Click;
            // 
            // DynamicWeighing
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1339, 663);
            Controls.Add(btnSaveDynamicWeighing);
            Controls.Add(dataDynamicTable);
            Controls.Add(lblConnectServer);
            Controls.Add(btnWeighing);
            Icon = (Icon)resources.GetObject("$this.Icon");
            Name = "DynamicWeighing";
            Text = "Динамическое взвешивание";
            Load += DynamicWeighing_Load;
            ((System.ComponentModel.ISupportInitialize)dataDynamicTable).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private Button btnWeighing;
        private Label lblConnectServer;
        private DataGridView dataDynamicTable;
        private Button btnSaveDynamicWeighing;
        private DataGridViewComboBoxColumn VagonNumber;
        private DataGridViewTextBoxColumn TotalWeightColumn;
        private DataGridViewComboBoxColumn TypeWeighing;
        private DataGridViewTextBoxColumn StartTimeColumn;
        private DataGridViewTextBoxColumn EndTimeColumn;
        private DataGridViewTextBoxColumn InvoiceWeighing;
        private DataGridViewTextBoxColumn InvoiceDateTime;
        private DataGridViewTextBoxColumn InvoiceNumber;
        private DataGridViewTextBoxColumn Cargo;
        private DataGridViewTextBoxColumn Consignee;
        private DataGridViewTextBoxColumn Shipper;
    }
}