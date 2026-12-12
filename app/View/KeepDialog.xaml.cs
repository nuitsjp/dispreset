using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace DisPreset.View;

public partial class KeepDialog : Window
{
    internal const int Duration = 15;
    private readonly Stopwatch _clock = new();

    internal KeepDialog()
    {
        InitializeComponent();
        TimeLeft.Maximum = Duration;
    }

    internal bool Ask()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += Tick;
        _clock.Start();
        UpdateCountdown(Duration);
        timer.Start();
        try
        {
            return ShowDialog() == true;
        }
        finally
        {
            timer.Stop();
            timer.Tick -= Tick;
        }
    }

    private void Tick(object? sender, EventArgs e)
    {
        var seconds = Duration - _clock.Elapsed.TotalSeconds;
        if (seconds <= 0)
        {
            DialogResult = false;
        }
        else
        {
            UpdateCountdown(seconds);
        }
    }

    private void UpdateCountdown(double seconds)
    {
        Remaining.Text = $"あと {Math.Ceiling(seconds)} 秒で直前の構成に戻ります。";
        TimeLeft.Value = seconds;
    }

    private void KeepClick(object sender, RoutedEventArgs e) => DialogResult = _clock.Elapsed.TotalSeconds < Duration;
}
