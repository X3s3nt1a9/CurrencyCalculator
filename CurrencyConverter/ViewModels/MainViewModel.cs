using System.Collections.ObjectModel;
using System.Globalization;
using CurrencyConverter.Models;
using CurrencyConverter.Services;

namespace CurrencyConverter.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IRateService _rateService;
    private bool _isConverting;

    public ObservableCollection<Valute> Currencies { get; } = [];

    private DateTime _selectedDate = DateTime.Today;
    public DateTime SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (SetProperty(ref _selectedDate, value))
                _ = LoadRatesAsync();
        }
    }

    private string _statusHint = "Загрузка курсов...";
    public string StatusHint
    {
        get => _statusHint;
        set => SetProperty(ref _statusHint, value);
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    private Valute? _fromCurrency;
    public Valute? FromCurrency
    {
        get => _fromCurrency;
        set
        {
            if (SetProperty(ref _fromCurrency, value))
                ConvertFromTo();
        }
    }

    private Valute? _toCurrency;
    public Valute? ToCurrency
    {
        get => _toCurrency;
        set
        {
            if (SetProperty(ref _toCurrency, value))
                ConvertFromTo();
        }
    }

    private string _fromAmountText = string.Empty;
    public string FromAmountText
    {
        get => _fromAmountText;
        set
        {
            if (SetProperty(ref _fromAmountText, value))
                ConvertFromTo();
        }
    }

    private string _toAmountText = string.Empty;
    public string ToAmountText
    {
        get => _toAmountText;
        set
        {
            if (SetProperty(ref _toAmountText, value))
                ConvertToFrom();
        }
    }

    public MainViewModel(IRateService rateService)
    {
        _rateService = rateService;
        _ = LoadRatesAsync();
    }

    public async Task LoadRatesAsync()
    {
        IsBusy = true;
        try
        {
            DateTime day = SelectedDate;
            string? prevFromCode = FromCurrency?.CharCode;
            string? prevToCode = ToCurrency?.CharCode;

            for (int attempt = 0; attempt < 14; attempt++)
            {
                DailyRates? rates = await _rateService.GetRatesAsync(day);

                if (rates is null || rates.Valute.Count == 0)
                {
                    StatusHint = $"Нет данных на {day:dd.MM.yyyy}, пробую день раньше...";
                    day = day.AddDays(-1);
                    continue;
                }

                Currencies.Clear();
                foreach (Valute v in rates.Valute.Values)
                    Currencies.Add(v);

                AddRub();

                _isConverting = true;
                try
                {
                    FromCurrency = FindByCode(prevFromCode) ?? FindByCode("RUB");
                    ToCurrency = FindByCode(prevToCode) ?? FindByCode("USD");
                }
                finally
                {
                    _isConverting = false;
                }

                StatusHint = $"Курсы на {day:dd.MM.yyyy}";
                ConvertFromTo();
                return;
            }

            StatusHint = "Не удалось загрузить курсы даже за 14 дней назад";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private Valute? FindByCode(string? charCode)
    {
        if (string.IsNullOrWhiteSpace(charCode))
            return null;

        return Currencies.FirstOrDefault(c =>
            string.Equals(c.CharCode, charCode, StringComparison.OrdinalIgnoreCase));
    }

    private void AddRub()
    {
        Currencies.Insert(0, new Valute
        {
            CharCode = "RUB",
            Nominal = 1,
            Name = "Российский рубль",
            Value = 1.0
        });
    }

    private void ConvertFromTo()
    {
        if (_isConverting || FromCurrency is null || ToCurrency is null)
            return;

        if (!IsValidRate(FromCurrency) || !IsValidRate(ToCurrency))
            return;

        _isConverting = true;
        try
        {
            if (!TryParseAmount(FromAmountText, out double amount))
            {
                ToAmountText = string.Empty;
                return;
            }

            double rubles = amount * FromCurrency.Value / FromCurrency.Nominal;
            double result = Math.Round(rubles * ToCurrency.Nominal / ToCurrency.Value, 4);
            ToAmountText = result.ToString(CultureInfo.CurrentCulture);
        }
        finally
        {
            _isConverting = false;
        }
    }

    private void ConvertToFrom()
    {
        if (_isConverting || FromCurrency is null || ToCurrency is null)
            return;

        if (!IsValidRate(FromCurrency) || !IsValidRate(ToCurrency))
            return;

        _isConverting = true;
        try
        {
            if (!TryParseAmount(ToAmountText, out double amount))
            {
                FromAmountText = string.Empty;
                return;
            }

            double rubles = amount * ToCurrency.Value / ToCurrency.Nominal;
            double result = Math.Round(rubles * FromCurrency.Nominal / FromCurrency.Value, 4);
            FromAmountText = result.ToString(CultureInfo.CurrentCulture);
        }
        finally
        {
            _isConverting = false;
        }
    }

    private static bool IsValidRate(Valute valute) =>
        valute.Nominal > 0 && valute.Value > 0 && !double.IsNaN(valute.Value) && !double.IsInfinity(valute.Value);

    private static bool TryParseAmount(string? text, out double value)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            value = 0;
            return false;
        }

        string normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && !double.IsNaN(value)
               && !double.IsInfinity(value);
    }
}