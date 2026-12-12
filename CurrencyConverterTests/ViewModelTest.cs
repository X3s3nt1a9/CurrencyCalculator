using System.Globalization;
using CurrencyConverter.Models;
using CurrencyConverter.Services;
using CurrencyConverter.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CurrencyConverterTests;

[TestClass]
public class MainViewModelTests
{
    private sealed class FakeRateService : IRateService
    {
        private readonly Func<DateTime, Task<DailyRates?>> _handler;

        public List<DateTime> RequestedDates { get; } = [];

        public FakeRateService(Func<DateTime, Task<DailyRates?>> handler)
        {
            _handler = handler;
        }

        public Task<DailyRates?> GetRatesAsync(DateTime date)
        {
            RequestedDates.Add(date);
            return _handler(date);
        }
    }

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

    [TestMethod]
    public async Task LoadRatesAsync_PopulatesRubAndDefaultsToRubAndUsd()
    {
        DateTime targetDate = new(2026, 12, 10);
        var service = new FakeRateService(day => Task.FromResult<DailyRates?>(CreateSampleRates(day, 90.0)));
        var vm = new MainViewModel(service);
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
        DateTime startDate = new(2026, 12, 6);
        DateTime expectedDate = new(2026, 12, 5);

        var service = new FakeRateService(day =>
        {
            if (day.Date == startDate.Date)
                return Task.FromResult<DailyRates?>(null);

            return Task.FromResult<DailyRates?>(CreateSampleRates(day, 88.5));
        });

        var vm = new MainViewModel(service);
        vm.SelectedDate = startDate;
        await vm.LoadRatesAsync();

        Assert.IsTrue(service.RequestedDates.Any(d => d.Date == startDate.Date));
        Assert.IsTrue(service.RequestedDates.Any(d => d.Date == expectedDate.Date));
        Assert.IsTrue(vm.StatusHint.Contains("05.12.2026"));
    }

    [TestMethod]
    public async Task LoadRatesAsync_After14MissingDays_SetsFailureHint()
    {
        var service = new FakeRateService(_ => Task.FromResult<DailyRates?>(null));
        var vm = new MainViewModel(service);
        vm.SelectedDate = new DateTime(2026, 12, 10);

        await vm.LoadRatesAsync();

        Assert.AreEqual("Не удалось загрузить курсы даже за 14 дней назад", vm.StatusHint);
    }

    [TestMethod]
    public async Task Convert_FromTo_RubToUsd_CalculatesExpectedAmount()
    {
        var service = new FakeRateService(_ => Task.FromResult<DailyRates?>(CreateSampleRates(DateTime.Today, 90.0)));
        var vm = new MainViewModel(service);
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
        var service = new FakeRateService(_ => Task.FromResult<DailyRates?>(CreateSampleRates(DateTime.Today, 90.0)));
        var vm = new MainViewModel(service);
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
        var service = new FakeRateService(_ => Task.FromResult<DailyRates?>(CreateSampleRates(DateTime.Today, 90.0)));
        var vm = new MainViewModel(service);
        await vm.LoadRatesAsync();

        vm.FromCurrency = vm.Currencies.First(c => c.CharCode == "JPY");
        vm.ToCurrency = vm.Currencies.First(c => c.CharCode == "USD");
        vm.FromAmountText = "300";

        double rubles = 300.0 * 60.0 / 100.0;
        double expected = Math.Round(rubles * 1.0 / 90.0, 4);
        Assert.AreEqual(expected.ToString(CultureInfo.CurrentCulture), vm.ToAmountText);
    }
}
