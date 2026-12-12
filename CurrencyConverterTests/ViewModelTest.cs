using System.Globalization;
using CurrencyConverter.Models;
using CurrencyConverter.Services;
using CurrencyConverter.ViewModels;
using Moq;

namespace CurrencyConverterTests;

[TestClass]
public class MainViewModelTests
{
    // USD: 90 руб. за 1 шт.; JPY: 60 руб. за 100 шт.
    private static DailyRates CreateSampleRates(DateTime date, double usdValue = 90.0) =>
        new()
        {
            Date = date,
            Valute = new Dictionary<string, Valute>
            {
                ["USD"] = new() { CharCode = "USD", Nominal = 1, Name = "Доллар США", Value = usdValue },
                ["JPY"] = new() { CharCode = "JPY", Nominal = 100, Name = "Японская иена", Value = 60.0 }
            }
        };

    // Сервис, который на любую дату отвечает курсами.
    // Каждый раз создаются новые объекты, как при настоящей загрузке.
    private static Mock<IRateService> CreateServiceWithRates()
    {
        var service = new Mock<IRateService>();
        service.Setup(s => s.GetRatesAsync(It.IsAny<DateTime>()))
               .ReturnsAsync(() => CreateSampleRates(DateTime.Today));
        return service;
    }

    // После загрузки по умолчанию выбраны RUB (первое поле) и USD (второе)
    private static async Task<MainViewModel> CreateLoadedViewModel()
    {
        var vm = new MainViewModel(CreateServiceWithRates().Object);
        await vm.LoadRatesAsync();
        return vm;
    }

    // ---------- Загрузка курсов ----------

    [TestMethod]
    public async Task LoadRatesAsync_PopulatesRubAndDefaultsToRubAndUsd()
    {
        DateTime targetDate = new(2026, 12, 10);
        var vm = new MainViewModel(CreateServiceWithRates().Object);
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
        service.Setup(s => s.GetRatesAsync(expectedDate)).ReturnsAsync(CreateSampleRates(expectedDate));

        var vm = new MainViewModel(service.Object);
        vm.SelectedDate = startDate;
        await vm.LoadRatesAsync();

        service.Verify(s => s.GetRatesAsync(startDate), Times.AtLeastOnce());
        service.Verify(s => s.GetRatesAsync(expectedDate), Times.AtLeastOnce());
        Assert.AreEqual("Курсы на 16.10.2020", vm.StatusHint);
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
    public async Task LoadRatesAsync_WhenServiceFails_ResetsBusyFlag()
    {
        var service = new Mock<IRateService>();
        service.Setup(s => s.GetRatesAsync(It.IsAny<DateTime>()))
               .ThrowsAsync(new HttpRequestException("Нет связи"));

        var vm = new MainViewModel(service.Object);

        // ViewModel сейчас не перехватывает ошибки сервиса, но индикатор загрузки сбрасывает
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => vm.LoadRatesAsync());
        Assert.IsFalse(vm.IsBusy);
    }

    [TestMethod]
    public async Task ChangingDate_KeepsSelectedCurrencies()
    {
        var vm = await CreateLoadedViewModel();
        vm.ToCurrency = vm.Currencies.First(c => c.CharCode == "JPY");

        vm.SelectedDate = new DateTime(2020, 10, 17);
        await vm.LoadRatesAsync();

        Assert.AreEqual("RUB", vm.FromCurrency?.CharCode);
        Assert.AreEqual("JPY", vm.ToCurrency?.CharCode);
        // Выбранная валюта должна быть из нового списка, а не из старого
        Assert.IsTrue(vm.Currencies.Contains(vm.ToCurrency!));
    }

    // ---------- Пересчёт ----------
    // Ожидаемые значения записаны вручную. Везде получаются целые числа,
    // поэтому тесты не зависят от региональных настроек.

    [TestMethod]
    public async Task Convert_FromTo_RubToUsd()
    {
        var vm = await CreateLoadedViewModel();

        vm.FromAmountText = "180";   // 180 руб. / 90

        Assert.AreEqual("2", vm.ToAmountText);
    }

    [TestMethod]
    public async Task Convert_ToFrom_UsdToRub()
    {
        var vm = await CreateLoadedViewModel();

        vm.ToAmountText = "2";       // 2 USD * 90

        Assert.AreEqual("180", vm.FromAmountText);
    }

    [TestMethod]
    public async Task Convert_RespectsNominal_JpyToUsd()
    {
        var vm = await CreateLoadedViewModel();
        vm.FromCurrency = vm.Currencies.First(c => c.CharCode == "JPY");

        vm.FromAmountText = "300";   // 300 * 60 / 100 = 180 руб.; 180 / 90 = 2 USD

        Assert.AreEqual("2", vm.ToAmountText);
    }

    [TestMethod]
    public async Task Convert_FractionalResult_IsRoundedTo4Digits()
    {
        var vm = await CreateLoadedViewModel();

        vm.FromAmountText = "100";   // 100 / 90 = 1,1111...

        // Результат разбираем в текущей локали, чтобы тест не зависел от запятой или точки
        double actual = double.Parse(vm.ToAmountText, CultureInfo.CurrentCulture);
        Assert.AreEqual(1.1111, actual, 0.00001);
    }

    [TestMethod]
    public async Task Convert_WhenCurrencyChanges_Recalculates()
    {
        var vm = await CreateLoadedViewModel();
        vm.FromAmountText = "90";
        Assert.AreEqual("1", vm.ToAmountText);     // 90 руб. = 1 USD

        vm.ToCurrency = vm.Currencies.First(c => c.CharCode == "JPY");

        Assert.AreEqual("150", vm.ToAmountText);   // 90 руб. = 150 JPY
    }

    // ---------- Ввод пользователя ----------

    [TestMethod]
    [DataRow("2,5")]
    [DataRow("2.5")]
    public async Task Convert_AcceptsCommaAndDot(string input)
    {
        var vm = await CreateLoadedViewModel();

        vm.ToAmountText = input;     // 2,5 USD * 90

        Assert.AreEqual("225", vm.FromAmountText);
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("12abc")]
    [DataRow("")]
    public async Task Convert_WrongInput_ClearsResult(string input)
    {
        var vm = await CreateLoadedViewModel();
        vm.FromAmountText = "100";   // сначала в результате есть число

        vm.FromAmountText = input;

        Assert.AreEqual("", vm.ToAmountText);
    }
}
