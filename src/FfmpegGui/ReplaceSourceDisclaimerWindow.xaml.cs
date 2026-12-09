using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FfmpegGui.Services;

namespace FfmpegGui
{
    /// <summary>
    /// 替换源文件的免责声明。确认按钮在倒计时结束前保持禁用；
    /// 取消、关闭、Alt+F4 都返回 false，调用方不得进入替换模式。
    /// </summary>
    public partial class ReplaceSourceDisclaimerWindow : Window
    {
        private readonly TimeSpan _minimumWait;
        private readonly Stopwatch _elapsed = new();
        private DispatcherTimer? _timer;

        public ReplaceSourceDisclaimerWindow() : this(TimeSpan.FromSeconds(10))
        {
        }

        internal ReplaceSourceDisclaimerWindow(TimeSpan minimumWait)
        {
            InitializeComponent();
            _minimumWait = minimumWait < TimeSpan.Zero ? TimeSpan.Zero : minimumWait;
            Opened += OnOpened;
            Closed += OnClosed;
        }

        private void OnOpened(object? sender, EventArgs e)
        {
            _elapsed.Restart();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _timer.Tick += (_, _) => UpdateCountdown();
            _timer.Start();
            UpdateCountdown();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer = null;
            }
            _elapsed.Stop();
        }

        private void UpdateCountdown()
        {
            var remaining = _minimumWait - _elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                if (ConfirmButton != null)
                    ConfirmButton.IsEnabled = true;
                if (CountdownText != null)
                    CountdownText.Text = LocalizationService.Instance["jpeg.replace.dialog.ready"];
                if (_timer != null)
                {
                    _timer.Stop();
                    _timer = null;
                }
                return;
            }

            if (ConfirmButton != null)
                ConfirmButton.IsEnabled = false;
            if (CountdownText != null)
            {
                var seconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
                CountdownText.Text = string.Format(
                    LocalizationService.Instance["jpeg.replace.dialog.wait"], seconds);
            }
        }

        private void Confirm_Click(object? sender, RoutedEventArgs e)
        {
            if (ConfirmButton?.IsEnabled != true) return;
            Close(true);
        }

        private void Cancel_Click(object? sender, RoutedEventArgs e)
        {
            Close(false);
        }
    }
}
