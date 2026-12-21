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
            L1 = new DataGridViewTextBoxColumn();
            R1 = new DataGridViewTextBoxColumn();
            L2 = new DataGridViewTextBoxColumn();
            R2 = new DataGridViewTextBoxColumn();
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
            dataDynamicTable.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
            dataDynamicTable.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dataDynamicTable.Columns.AddRange(new DataGridViewColumn[] { VagonNumber, TotalWeightColumn, L1, R1, L2, R2, TypeWeighing, StartTimeColumn, EndTimeColumn, InvoiceWeighing, InvoiceDateTime, InvoiceNumber, Cargo, Consignee, Shipper });
            dataDynamicTable.Location = new Point(39, 70);
            dataDynamicTable.Name = "dataDynamicTable";
            dataDynamicTable.Size = new Size(1454, 454);
            dataDynamicTable.TabIndex = 25;
            dataDynamicTable.CellContentClick += dataGridViewReceipts_CellContentClick;
            // 
            // VagonNumber
            // 
            VagonNumber.DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox;
            VagonNumber.HeaderText = "Номер вагона";
            VagonNumber.Name = "VagonNumber";
            VagonNumber.Resizable = DataGridViewTriState.True;
            VagonNumber.Width = 82;
            // 
            // TotalWeightColumn
            // 
            TotalWeightColumn.HeaderText = "Общий вес";
            TotalWeightColumn.Name = "TotalWeightColumn";
            TotalWeightColumn.ReadOnly = true;
            TotalWeightColumn.Width = 87;
            // 
            // L1
            // 
            L1.HeaderText = "Платформа 1 левая сторона";
            L1.Name = "L1";
            L1.Width = 131;
            // 
            // R1
            // 
            R1.HeaderText = "Платформа 1 правая сторона";
            R1.Name = "R1";
            R1.Width = 137;
            // 
            // L2
            // 
            L2.HeaderText = "Платорма 2 левая сторона";
            L2.Name = "L2";
            L2.Width = 123;
            // 
            // R2
            // 
            R2.HeaderText = "Платформа 2 правая сторона";
            R2.Name = "R2";
            R2.Width = 137;
            // 
            // TypeWeighing
            // 
            TypeWeighing.HeaderText = "Тип взвешивания";
            TypeWeighing.Items.AddRange(new object[] { "Тара", "Брутто" });
            TypeWeighing.Name = "TypeWeighing";
            TypeWeighing.Width = 98;
            // 
            // StartTimeColumn
            // 
            StartTimeColumn.HeaderText = "Начало";
            StartTimeColumn.Name = "StartTimeColumn";
            StartTimeColumn.ReadOnly = true;
            StartTimeColumn.Width = 74;
            // 
            // EndTimeColumn
            // 
            EndTimeColumn.HeaderText = "Окончание";
            EndTimeColumn.Name = "EndTimeColumn";
            EndTimeColumn.ReadOnly = true;
            EndTimeColumn.Width = 94;
            // 
            // InvoiceWeighing
            // 
            InvoiceWeighing.HeaderText = "Вес по накладной";
            InvoiceWeighing.Name = "InvoiceWeighing";
            InvoiceWeighing.Width = 119;
            // 
            // InvoiceDateTime
            // 
            InvoiceDateTime.HeaderText = "Дата накладной";
            InvoiceDateTime.Name = "InvoiceDateTime";
            InvoiceDateTime.Width = 109;
            // 
            // InvoiceNumber
            // 
            InvoiceNumber.HeaderText = "Номер накладной";
            InvoiceNumber.Name = "InvoiceNumber";
            InvoiceNumber.Width = 121;
            // 
            // Cargo
            // 
            Cargo.HeaderText = "Груз";
            Cargo.Name = "Cargo";
            Cargo.Width = 56;
            // 
            // Consignee
            // 
            Consignee.HeaderText = "Грузополучатель";
            Consignee.Name = "Consignee";
            Consignee.Width = 127;
            // 
            // Shipper
            // 
            Shipper.HeaderText = "Грузоотправитель";
            Shipper.Name = "Shipper";
            Shipper.Width = 132;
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
            ClientSize = new Size(1494, 663);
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
        private DataGridViewTextBoxColumn L1;
        private DataGridViewTextBoxColumn R1;
        private DataGridViewTextBoxColumn L2;
        private DataGridViewTextBoxColumn R2;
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