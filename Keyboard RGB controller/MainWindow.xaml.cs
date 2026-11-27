using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TufRgbControl
{
    public partial class MainWindow : Window
    {
        private readonly AsusRgbController _rgbController;
        private readonly DispatcherTimer _effectTimer;
        private double _hue = 0;
        private bool _policeToggle = false;
        private bool _isInitialized = false;
        private readonly DispatcherTimer _applyDebounce;

        public MainWindow()
        {
            InitializeComponent();
            _rgbController = new AsusRgbController();

            // Таймер для кастомних програмних ефектів (оновлення кожні 50 мс)
            _effectTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _effectTimer.Tick += EffectTimer_Tick;

            // Debounce: щоб при перетягуванні повзунка не засипати драйвер сотнями викликів
            _applyDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _applyDebounce.Tick += (_, _) =>
            {
                _applyDebounce.Stop();
                ApplyCurrentSettings();
            };

            // Вікно не вище за робочу область екрана
            MaxHeight = SystemParameters.WorkArea.Height;

            _isInitialized = true;
            UpdateColorPreview();
        }

        private void ColorSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isInitialized) return;

            TextR.Text = ((int)SliderR.Value).ToString();
            TextG.Text = ((int)SliderG.Value).ToString();
            TextB.Text = ((int)SliderB.Value).ToString();

            UpdateColorPreview();

            // Для апаратних режимів застосовуємо колір на льоту (з debounce).
            // Кастомні ефекти (веселка/сирена) керують кольором самі.
            if (!IsCustomMode(GetSelectedModeTag()))
            {
                _applyDebounce.Stop();
                _applyDebounce.Start();
            }
        }

        private void UpdateColorPreview()
        {
            byte r = (byte)SliderR.Value;
            byte g = (byte)SliderG.Value;
            byte b = (byte)SliderB.Value;
            ColorPreview.Background = new SolidColorBrush(Color.FromRgb(r, g, b));
        }

        private void PresetColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string rgbStr)
            {
                var parts = rgbStr.Split(',');
                SliderR.Value = byte.Parse(parts[0]);
                SliderG.Value = byte.Parse(parts[1]);
                SliderB.Value = byte.Parse(parts[2]);

                _applyDebounce.Stop();
                ApplyCurrentSettings();
            }
        }

        private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isInitialized) return;

            int level = (int)BrightnessSlider.Value;
            string[] labels = { "Вимкнено (0)", "33% (Рівень 1)", "66% (Рівень 2)", "100% (Рівень 3)" };
            BrightnessLabel.Text = labels[level];

            bool ok = _rgbController.SetBrightness(level);
            StatusText.Text = ok
                ? $"Яскравість: {labels[level]}"
                : $"Помилка яскравості: {_rgbController.LastError}";
        }

        private void ModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            ApplyCurrentSettings();
        }

        private void SpeedComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            ApplyCurrentSettings();
        }

        private void ApplyButton_Click(object sender, RoutedEventArgs e)
        {
            ApplyCurrentSettings();
        }

        private void ApplyCurrentSettings()
        {
            string modeTag = GetSelectedModeTag();
            AuraSpeed speed = GetSelectedSpeed();

            // Зупиняємо таймери перед зміною режиму
            _applyDebounce.Stop();
            _effectTimer.Stop();

            if (modeTag == "CustomRainbow")
            {
                _effectTimer.Interval = TimeSpan.FromMilliseconds(speed == AuraSpeed.Fast ? 25 : speed == AuraSpeed.Normal ? 50 : 100);
                _effectTimer.Start();
                StatusText.Text = "Активний кастомний ефект: Плавна веселка";
                return;
            }

            if (modeTag == "CustomPolice")
            {
                _effectTimer.Interval = TimeSpan.FromMilliseconds(speed == AuraSpeed.Fast ? 150 : speed == AuraSpeed.Normal ? 300 : 500);
                _effectTimer.Start();
                StatusText.Text = "Активний кастомний ефект: Сирена";
                return;
            }

            // Апаратні режими контролера ASUS
            AuraMode auraMode = Enum.Parse<AuraMode>(modeTag);
            byte r = (byte)SliderR.Value;
            byte g = (byte)SliderG.Value;
            byte b = (byte)SliderB.Value;

            bool success = _rgbController.SetRgb(auraMode, r, g, b, speed);
            StatusText.Text = success
                ? $"Застосовано: {modeTag} ({r}, {g}, {b})"
                : $"Помилка: {_rgbController.LastError} (запустіть від імені адміністратора, перевірте що встановлено ASUS System Control Interface)";
        }

        // Логіка кастомних ефектів
        private void EffectTimer_Tick(object? sender, EventArgs e)
        {
            string modeTag = GetSelectedModeTag();

            if (modeTag == "CustomRainbow")
            {
                _hue = (_hue + 2) % 360;
                var (r, g, b) = HsvToRgb(_hue, 1.0, 1.0);
                if (!_rgbController.SetRgb(AuraMode.Static, r, g, b)) { StopEffectWithError(); return; }
                ColorPreview.Background = new SolidColorBrush(Color.FromRgb(r, g, b));
            }
            else if (modeTag == "CustomPolice")
            {
                _policeToggle = !_policeToggle;
                byte r = _policeToggle ? (byte)255 : (byte)0;
                byte b = _policeToggle ? (byte)0 : (byte)255;
                if (!_rgbController.SetRgb(AuraMode.Static, r, 0, b)) { StopEffectWithError(); return; }
                ColorPreview.Background = new SolidColorBrush(Color.FromRgb(r, 0, b));
            }
        }

        private void StopEffectWithError()
        {
            _effectTimer.Stop();
            StatusText.Text = $"Ефект зупинено, помилка: {_rgbController.LastError}";
        }

        private static bool IsCustomMode(string tag) => tag == "CustomRainbow" || tag == "CustomPolice";

        private string GetSelectedModeTag()
        {
            return (ModeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Static";
        }

        private AuraSpeed GetSelectedSpeed()
        {
            string tag = (SpeedComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Normal";
            return Enum.Parse<AuraSpeed>(tag);
        }

        // Конвертація HSV у RGB для плавної зміни спектру
        private static (byte r, byte g, byte b) HsvToRgb(double h, double s, double v)
        {
            double c = v * s;
            double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
            double m = v - c;

            double r1 = 0, g1 = 0, b1 = 0;
            if (h < 60) { r1 = c; g1 = x; b1 = 0; }
            else if (h < 120) { r1 = x; g1 = c; b1 = 0; }
            else if (h < 180) { r1 = 0; g1 = c; b1 = x; }
            else if (h < 240) { r1 = 0; g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; g1 = 0; b1 = c; }
            else { r1 = c; g1 = 0; b1 = x; }

            return ((byte)((r1 + m) * 255), (byte)((g1 + m) * 255), (byte)((b1 + m) * 255));
        }

        protected override void OnClosed(EventArgs e)
        {
            _effectTimer.Stop();
            _applyDebounce.Stop();
            _rgbController.Dispose();
            base.OnClosed(e);
        }
    }
}
