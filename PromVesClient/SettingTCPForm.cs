using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using PromVesClient.Service;
using System.Windows.Forms;

namespace PromVesClient
{
    public partial class SettingTCPForm : Form
    {
        private readonly IIPConnectConfigService _ipConnectConfigService;

        public SettingTCPForm(IIPConnectConfigService ipConnectConfigService)
        {
            InitializeComponent();
            _ipConnectConfigService = ipConnectConfigService;
        }

        private void label1_Click(object sender, EventArgs e)
        {

        }

        private async void SettingTCPForm_Load(object sender, EventArgs e)
        {
            // Загружаем сохранённые значения IP-адреса и признака его использования.
            var ipAddress = await _ipConnectConfigService.LoadIpAddressAsync();
            bool useIpAddress = await _ipConnectConfigService.LoadUseIpAddressAsync();

            IPtextBox.Text = ipAddress?.ToString() ?? string.Empty;
            // Индекс 0 — «Да», индекс 1 — «Нет».
            cbUseAddress.SelectedIndex = useIpAddress ? 0 : 1;
        }

        private void groupBox1_Enter(object sender, EventArgs e)
        {

        }

        private async void btnSaveSettingTCP_Click(object sender, EventArgs e)
        {
            try
            {
                // Пункт «Да» соответствует true, пункт «Нет» — false.
                bool useIpAddress = cbUseAddress.SelectedItem?.ToString() == "Да";
                await _ipConnectConfigService.SaveIpAddressAsync(IPtextBox.Text, useIpAddress);

                MessageBox.Show(
                    "IP-адрес сохранён.",
                    "Настройки",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (FormatException ex)
            {
                MessageBox.Show(
                    ex.Message,
                    "Ошибка",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                IPtextBox.Focus();
            }
            catch (IOException ex)
            {
                MessageBox.Show(
                    $"Не удалось сохранить IP-адрес: {ex.Message}",
                    "Ошибка",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch (UnauthorizedAccessException ex)
            {
                MessageBox.Show(
                    $"Нет доступа к файлу конфигурации: {ex.Message}",
                    "Ошибка",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void cbUseAddress_SelectedIndexChanged(object sender, EventArgs e)
        {

        }
    }
}
