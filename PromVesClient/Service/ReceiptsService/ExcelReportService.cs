using ClosedXML.Excel;
using Microsoft.Extensions.Logging;
using PromVesClient.DTO;
using PromVesClient.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Excel = Microsoft.Office.Interop.Excel;
namespace PromVesClient.Service.ReceiptsService
{
    public  class ExcelReportService
    {
        private readonly ILogger<ExcelReportService> _logger;
        public ExcelReportService(ILogger<ExcelReportService> logger) 
        {
            _logger = logger;
        }
        public async Task<ServiceResult> CreateReport(List<ReceiptDtoExcel> cards, string operatorName)
        {
            try
            {
                string reportPath = Path.Combine(AppContext.BaseDirectory, "Report.xlsx");

                using (var workbook = new XLWorkbook("Templates\\CardTemplate.xlsx"))
                {
                    var ws = workbook.Worksheet(1);

                    int row = 1;
                    //получам значение названий колонок 
                    var headersResult = await SetHeaders();

                    if (!headersResult.Success)
                    {
                        return ServiceResult.Fail(headersResult.Message);
                    }

                    //записываем название колонок
                    var columns = headersResult.Data;

                    // Заголовки
                    for (int i = 0; i < columns.Count; i++)
                    {
                        ws.Cell(1, i + 1).Value = columns[i].Header;
                    }
                    row += 1;

                    foreach (var card in cards)
                    {
                        for (int i = 0; i < columns.Count; i++)
                        {
                            var value = GetCardValue(card, columns[i].Key);

                            ws.Cell(row, i + 1).Value = XLCellValue.FromObject(value);
                        }

                        row++;
                    }

                    if (row > 2)
                    {
                        // Границы для всех заполненных строк 1 - начальная строка, 2 - начальный столбец, 3 - конечная строка, 4 - конечный столбец
                        var range = ws.Range(1, 1, row - 1, headersResult.Data.Count);
                        //ws.Cell(row, 1).Value = $"Сумма Нетто: {cards[cards.Count - 1].NetWeight} т.";
                        ws.Cell(row, 1).Value = $"Дата: {DateTime.Today.ToString("dd.MM.yyyy")}";
                        ws.Cell(row + 1, 1).Value = $"Время: {DateTime.Now:HH:mm:ss}";
                        //ws.Cell(row + 3, 1).Value = $"Оператор: {operatorName}";

                        //ws.Cell(row, 1).Style.Font.FontSize = 16;
                        //ws.Cell(row + 1, 1).Style.Font.FontSize = 16;
                        //ws.Cell(row + 2, 1).Style.Font.FontSize = 16;
                        //ws.Cell(row + 3, 1).Style.Font.FontSize = 16;
                        //ws.dataRange.Style.Font.FontSize = 11;

                        var headerRange = ws.Range(1, 1, 1, headersResult.Data.Count);

                        // Основной диапазон
                        var usedRange = ws.RangeUsed();

                        // Перенос текста внутри ячеек
                        usedRange.Style.Alignment.WrapText = true;

                        // Вертикальное выравнивание
                        usedRange.Style.Alignment.Vertical =
                            XLAlignmentVerticalValues.Center;

                        // Границы
                        usedRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                        usedRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                        // Убираем границы у последних двух строк
                        var lastRow = ws.LastRowUsed().RowNumber();
                        var lastTwoRows = ws.Range(
                            lastRow - 1,
                            1,
                            lastRow,
                            headersResult.Data.Count
                        );

                        lastTwoRows.Style.Border.LeftBorder = XLBorderStyleValues.None;
                        lastTwoRows.Style.Border.RightBorder = XLBorderStyleValues.None;
                        lastTwoRows.Style.Border.TopBorder = XLBorderStyleValues.None;
                        lastTwoRows.Style.Border.BottomBorder = XLBorderStyleValues.None;
                        // Заголовок
                        headerRange.Style.Font.FontSize = 9;
                        headerRange.Style.Font.Bold = true;

                        // Перенос текста в заголовках
                        headerRange.Style.Alignment.WrapText = true;

                        // Выравнивание заголовков по центру
                        headerRange.Style.Alignment.Horizontal =
                            XLAlignmentHorizontalValues.Center;

                        headerRange.Style.Alignment.Vertical =
                            XLAlignmentVerticalValues.Center;

                        // Автоподбор ширины колонок
                        ws.Columns().AdjustToContents();

                        // Вписать лист в одну страницу по ширине
                        ws.PageSetup.PagesWide = 1;
                        ws.PageSetup.PagesTall = 0;
                        //range.Style.Alignment.ShrinkToFit = true;
                    }

                    workbook.SaveAs(reportPath);
                }
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(AppContext.BaseDirectory, "Report.xlsx"),
                    Verb = "print",
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = true
                };

                Process.Start(psi);
                return ServiceResult.Ok();
            }
            catch (FileNotFoundException ex)
            {
                _logger.LogError($"Шаблон отсутствует: {ex.Message}");
                return ServiceResult.Fail($"Шаблон отсутствует: {ex.Message}");
            }
            catch (DirectoryNotFoundException ex)
            {
                _logger.LogError($"Папки Templates нет: {ex.Message}");
                return ServiceResult.Fail($"Отсвутвует корневая папка Templates нет: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogError($"Нет прав на изменение: {ex.Message}");
                return ServiceResult.Fail($"У вас нет прав на изменение файла: {ex.Message}");
            }
            catch (IOException ex)
            {
                _logger.LogError($"Файл занят другим процессом: {ex.Message}");
                return ServiceResult.Fail($"Файл занят другим процессом: {ex.Message}");
            }
            catch (FileFormatException ex)
            {
                _logger.LogError($"Файл поврежден: {ex.Message}");
                return ServiceResult.Fail($"Корневой файл поврежден: {ex.Message}");
            }
            catch (Exception ex)
            {
                 _logger.LogError($"Неизвестная ошибка: {ex.Message}");
                return ServiceResult.Fail($"Неизвестная ошибка: {ex.Message}");
            }
            
            
            //PrintExcel(reportPath);
        }
        //метод получения вывода значений для первой строки Excel
        public async Task<ServiceResult<List<ExcelColumn>>> SetHeaders()
        {
            try
            {
                //считываем текс файла настроек видимости данных
                string json = File.ReadAllText(
            "Configuration/ReceiptPrintSettings.json");
                //десереализуем его
                var settings = JsonSerializer
                    .Deserialize<Dictionary<string, bool>>(json);

                if (settings == null)
                {
                    return ServiceResult<List<ExcelColumn>>
                        .Fail("Настройки не найдены.");
                }
                //словарь данных
                var translations = new Dictionary<string, string>
                {
                    ["VagonNumber"] = "Номер вагона",
                    ["L1"] = "Левая сторона 1",
                    ["R1"] = "Правая сторона 1",
                    ["L2"] = "Левая сторона 2",
                    ["R2"] = "Правая сторона 2",
                    ["TareWeight"] = "Вес тары", 
                    ["GrossWeight"] = "Вес брутто",
                    ["NetWeight"] = "Вес нетто",
                    ["LoadCapacity"] = "Грузоподъёмность",
                    ["LoadDeviation"] = "Отклонение",
                    ["FirstCart"] = "Первая тележка",
                    ["SecondCart"] = "Вторая тележка",
                    ["DifferenceCarts"] = "Разница тележек",
                    ["LeftSide"] = "Левая сторона",
                    ["RightSide"] = "Правая сторона",
                    ["DifferenceSides"] = "Разница сторон",
                    ["TypeWeighing"] = "Тип взвешивания",
                    ["Shipper"] = "Грузоотправитель",
                    ["Consignee"] = "Грузополучатель",
                    ["Cargo"] = "Груз",
                    ["InvoiceNumber"] = "Номер накладной",
                    ["InvoiceDateTime"] = "Дата и время накладной",
                    ["InvoiceWeighing"] = "Взвешивание по накладной"
                };
                //сохраняем в лист те данные, которые имеют тип true
                var result = settings
                    .Where(x => x.Value) //аналогия с  x.Value == true
                    .Select(x => new ExcelColumn
                    {
                        Key = x.Key,
                        Header = translations[x.Key]
                    })
                    .ToList();

                return ServiceResult<List<ExcelColumn>>.Ok(result);
            }
            catch (FileNotFoundException ex)
            {
                _logger.LogError("Файл ReceiptPrintSettings.json не найден: " + ex.Message);
                return ServiceResult<List<ExcelColumn>>
                .Fail("Файл ReceiptPrintSettings.json не найден: " + ex.Message);
                // return ServiceResult<List<string>>.Fail("Файл ReceiptPrintSettings.json не найден: " + ex.Message);
            }
            catch (DirectoryNotFoundException ex)
            {
                _logger.LogError("Папка Configuration не найдена: " + ex.Message);
                return ServiceResult<List<ExcelColumn>>.Fail("Папка Configuration не найдена: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogError("Нет прав для чтения файла: " + ex.Message);
                return ServiceResult<List<ExcelColumn>>.Fail("Нет прав для чтения файла: " + ex.Message);
            }
            catch (ArgumentException ex)
            {
                _logger.LogError("Некорректный путь: " + ex.Message);
                return ServiceResult<List<ExcelColumn>>.Fail("Некорректный путь: " + ex.Message);
            }
            catch (JsonException ex)
            {
                _logger.LogError("JSON некорректный или его структура не соответствует ожидаемой: " + ex.Message);
                return ServiceResult<List<ExcelColumn>>.Fail("JSON некорректный или его структура не соответствует ожидаемой: " + ex.Message);
            }
            catch (KeyNotFoundException ex)
            {
                _logger.LogError(ex, "В словаре переводов отсутствует ключ из JSON.");
                return ServiceResult<List<ExcelColumn>>.Fail(
                    "В словаре переводов отсутствует настройка из JSON: " + ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError("Произошла неизвестная ошибка: " + ex.Message);
                return ServiceResult<List<ExcelColumn>>
                .Fail("Произошла неизвестная ошибка: " + ex.Message);
                // return ServiceResult<List<string>>.Fail("Произошла неизвестная ошибка: "+ ex.Message);
            }

        }
        private object? GetCardValue(ReceiptDtoExcel card, string propertyName)
        {
            return propertyName switch
            {
                "VagonNumber" => card.VagonNumber,
                "L1" => card.L1,
                "R1" => card.R1,
                "L2" => card.L2,
                "R2" => card.R2,
                "TareWeight" => card.TareWeight,
                "GrossWeight" => card.GrossWeight,
                "NetWeight" => card.NetWeight,
                "LoadCapacity" => card.LoadCapacity,
                "LoadDeviation" => card.LoadDeviation,
                "FirstCart" => card.FirstCart,
                "SecondCart" => card.SecondCart,
                "DifferenceCarts" => card.DifferenceCarts,
                "LeftSide" => card.LeftSide,
                "RightSide" => card.RightSide,
                "DifferenceSides" => card.DifferenceSides,
                "TypeWeighing" => card.TypeWeighing,
                "Shipper" => card.Shipper,
                "Consignee" => card.Consignee,
                "Cargo" => card.Cargo,
                "InvoiceNumber" => card.InvoiceNumber,
                "InvoiceDateTime" => card.InvoiceDateTime,
                "InvoiceWeighing" => card.InvoiceWeighing,
                _ => null
            };
        }
        private void PrintExcel(string filePath)
        {
            Excel.Application excel = null;
            Excel.Workbook workbook = null;

            try
            {
                excel = new Excel.Application
                {
                    Visible = false,
                    DisplayAlerts = false
                };

                workbook = excel.Workbooks.Open(filePath);

                // Печать на принтер по умолчанию
                workbook.PrintOut();

                workbook.Close(false);
                excel.Quit();
            }
            finally
            {
                if (workbook != null)
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(workbook);

                if (excel != null)
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(excel);

                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        //public void PrintOut()

        //метод сохранения файла
        public async Task<ServiceResult> SaveReport(List<ReceiptDtoExcel> cards, string savePath)
        {
            try
            {
                string templatePath = Path.Combine(
                    AppContext.BaseDirectory,
                    "Templates",
                    "CardTemplate.xlsx");

                using var workbook = new XLWorkbook(templatePath);
                //берем первый лист
                var ws = workbook.Worksheet(1);

                int row = 1;
                //получам значение названий колонок 
                var headersResult = await SetHeaders();

                if (!headersResult.Success)
                {
                    return ServiceResult.Fail(headersResult.Message);
                }

                //записываем название колонок
                var columns = headersResult.Data;

                // Заголовки
                for (int i = 0; i < columns.Count; i++)
                {
                    ws.Cell(1, i + 1).Value = columns[i].Header;
                }
                row += 1;

                foreach (var card in cards)
                {
                    for (int i = 0; i < columns.Count; i++)
                    {
                        var value = GetCardValue(card, columns[i].Key);

                        ws.Cell(row, i + 1).Value = XLCellValue.FromObject(value);
                    }

                    row++;
                }

                if (row > 2)
                {
                    // Границы для всех заполненных строк 1 - начальная строка, 2 - начальный столбец, 3 - конечная строка, 4 - конечный столбец
                    var range = ws.Range(1, 1, row - 1, headersResult.Data.Count);
                    //ws.Cell(row, 1).Value = $"Сумма Нетто: {cards[cards.Count - 1].NetWeight} т.";
                    ws.Cell(row, 1).Value = $"Дата: {DateTime.Today.ToString("dd.MM.yyyy")}";
                    ws.Cell(row + 1, 1).Value = $"Время: {DateTime.Now:HH:mm:ss}";
                    //ws.Cell(row + 3, 1).Value = $"Оператор: {operatorName}";

                    //ws.Cell(row, 1).Style.Font.FontSize = 16;
                    //ws.Cell(row + 1, 1).Style.Font.FontSize = 16;
                    //ws.Cell(row + 2, 1).Style.Font.FontSize = 16;
                    //ws.Cell(row + 3, 1).Style.Font.FontSize = 16;
                    //ws.dataRange.Style.Font.FontSize = 11;

                    var headerRange = ws.Range(1, 1, 1, headersResult.Data.Count);

                    // Основной диапазон
                    var usedRange = ws.RangeUsed();

                    // Перенос текста внутри ячеек
                    usedRange.Style.Alignment.WrapText = true;

                    // Вертикальное выравнивание
                    usedRange.Style.Alignment.Vertical =
                        XLAlignmentVerticalValues.Center;

                    // Границы
                    usedRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    usedRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                    // Убираем границы у последних двух строк
                    var lastRow = ws.LastRowUsed().RowNumber();

                    var lastTwoRows = ws.Range(
                        lastRow - 1,
                        1,
                        lastRow,
                        headersResult.Data.Count
                    );

                    lastTwoRows.Style.Border.LeftBorder = XLBorderStyleValues.None;
                    lastTwoRows.Style.Border.RightBorder = XLBorderStyleValues.None;
                    lastTwoRows.Style.Border.TopBorder = XLBorderStyleValues.None;
                    lastTwoRows.Style.Border.BottomBorder = XLBorderStyleValues.None;
                    // Заголовок
                    headerRange.Style.Font.FontSize = 9;
                    headerRange.Style.Font.Bold = true;

                    // Перенос текста в заголовках
                    headerRange.Style.Alignment.WrapText = true;

                    // Выравнивание заголовков по центру
                    headerRange.Style.Alignment.Horizontal =
                        XLAlignmentHorizontalValues.Center;

                    headerRange.Style.Alignment.Vertical =
                        XLAlignmentVerticalValues.Center;

                    // Автоподбор ширины колонок
                    ws.Columns().AdjustToContents();

                    // Вписать лист в одну страницу по ширине
                    ws.PageSetup.PagesWide = 1;
                    ws.PageSetup.PagesTall = 0;
                    //range.Style.Alignment.ShrinkToFit = true;
                }

                workbook.SaveAs(savePath);

                return ServiceResult.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError($"Не смогли сохранить квитанцию (отчет), причина: {ex.Message}");
                return ServiceResult.Fail(ex.Message);
            }
        }
    }
}
