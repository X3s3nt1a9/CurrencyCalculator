using System.Globalization;
using CurrencyConverter.Models;
using CurrencyConverter.Services;
using CurrencyConverter.ViewModels;
using Moq;

namespace CurrencyConverterTests;

[TestClass]
public class MainViewModelTests
{
    private static DailyRates CreateSampleRates(DateTime date, double usdValue = 90.0, int usdNominal = 1) =>
        new()
        {
            Date = date,
            Valute = new Dictionary<string, Valute>
            {
                ["USD"] = new()
                {
                    CharCode = "USD",
                    Nominal = usdNominal,
                    Name = "Доллар США",
                    Value = usdValue
                },
                ["JPY"] = new()
                {
                    CharCode = "JPY",
                    Nominal = 100,
                    Name = "Японская иена",
                    Value = 60.0
                }
            }
        };

    // Сервис, который на любую дату отвечает одними и теми же курсами
    private static Mock<IRateService> CreateServiceWithRates(double usdValue = 90.0)
    {
        var service = new Mock<IRateService>();
        service.Setup(s => s.GetRatesAsync(It.IsAny<DateTime>()))
               .ReturnsAsync(CreateSampleRates(DateTime.Today, usdValue));
        return service;
    }

    [TestMethod]
    public async Task LoadRatesAsync_PopulatesRubAndDefaultsToRubAndUsd()
    {
        DateTime targetDate = new(2026, 12, 10);
        var service = CreateServiceWithRates();
        var vm = new MainViewModel(service.Object);
        vm.SelectedDate = targetDate;

        await vm.LoadRatesAsync();

        Assert.IsTrue(vm.Currencies.Any(c => c.CharCode == "RUB"));
        Assert.IsTrue(vm.Currencies.Any(c => c.CharCode == "USD"));
        Assert.AreEqual("RUB", vm.FromCurrency?.CharCode);
        Assert.AreEqual("USD", vm.ToCurrency?.CharCode);
        Assert.AreEqual($"Курсы на {targetDate:dd.MM.yyyy}", vm.StatusHint);
    }

    [TestMethod]
    public async Task LoadRatesAsync_FallsBackToPreviousDayWhenNull()
    {
        // Даты в прошлом, чтобы стартовая загрузка (на сегодня) их не затрагивала
        DateTime startDate = new(2020, 10, 17);
        DateTime expectedDate = new(2020, 10, 16);

        var service = new Mock<IRateService>();
        service.Setup(s => s.GetRatesAsync(It.IsAny<DateTime>())).ReturnsAsync((DailyRates?)null);
        service.Setup(s => s.GetRatesAsync(expectedDate)).ReturnsAsync(CreateSampleRates(expectedDate, 88.5));

        var vm = new MainViewModel(service.Object);
        vm.SelectedDate = startDate;
        await vm.LoadRatesAsync();

        service.Verify(s => s.GetRatesAsync(startDate), Times.AtLeastOnce());
        service.Verify(s => s.GetRatesAsync(expectedDate), Times.AtLeastOnce());
        Assert.IsTrue(vm.StatusHint.Contains("16.10.2020"));
    }

    [TestMethod]
    public async Task LoadRatesAsync_After14MissingDays_SetsFailureHint()
    {
        var service = new Mock<IRateService>();
        service.Setup(s => s.GetRatesAsync(It.IsAny<DateTime>())).ReturnsAsync((DailyRates?)null);

        var vm = new MainViewModel(service.Object);
        vm.SelectedDate = new DateTime(2026, 12, 10);

        await vm.LoadRatesAsync();

        Assert.AreEqual("Не удалось загрузить курсы даже за 14 дней назад", vm.StatusHint);
    }

    [TestMethod]
    public async Task Convert_FromTo_RubToUsd_CalculatesExpectedAmount()
    {
        var service = CreateServiceWithRates(usdValue: 90.0);
        var vm = new MainViewModel(service.Object);
        await vm.LoadRatesAsync();

        vm.FromCurrency = vm.Currencies.First(c => c.CharCode == "RUB");
        vm.ToCurrency = vm.Currencies.First(c => c.CharCode == "USD");
        vm.FromAmountText = "180";

        double expected = Math.Round(180.0 * 1.0 / 1 / (90.0 / 1), 4);
        Assert.AreEqual(expected.ToString(CultureInfo.CurrentCulture), vm.ToAmountText);
    }

    [TestMethod]
    public async Task Convert_ToFrom_UsdToRub_CalculatesExpectedAmount()
    {
        var service = CreateServiceWithRates(usdValue: 90.0);
        var vm = new MainViewModel(service.Object);
        await vm.LoadRatesAsync();

        vm.FromCurrency = vm.Currencies.First(c => c.CharCode == "RUB");
        vm.ToCurrency = vm.Currencies.First(c => c.CharCode == "USD");
        vm.ToAmountText = "2";

        double expected = Math.Round(2.0 * 90.0 / 1 / (1.0 / 1), 4);
        Assert.AreEqual(expected.ToString(CultureInfo.CurrentCulture), vm.FromAmountText);
    }

    [TestMethod]
    public async Task Convert_RespectsNominal_WhenConvertingJpyToUsd()
    {
        var service = CreateServiceWithRates(usdValue: 90.0);
        var vm = new MainViewModel(service.Object);
        await vm.LoadRatesAsync();

        vm.FromCurrency = vm.Currencies.First(c => c.CharCode == "JPY");
        vm.ToCurrency = vm.Currencies.First(c => c.CharCode == "USD");
        vm.FromAmountText = "300";

        double rubles = 300.0 * 60.0 / 100.0;
        double expected = Math.Round(rubles * 1.0 / 90.0, 4);
        Assert.AreEqual(expected.ToString(CultureInfo.CurrentCulture), vm.ToAmountText);
    }
}
