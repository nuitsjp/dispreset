using System;

namespace DisPreset;

internal interface IDisplays
{
    DisplayLayout Capture();
    DisplayLayout Prepare(DisplayLayout layout);
    DisplayLayout Apply(DisplayLayout layout, bool persist);
    void SetEffects(DisplayLayout desired, DisplayLayout active);
}

internal sealed class DisplaySwitch(IDisplays displays)
{
    internal void Run(DisplayLayout requested) => Run(requested, automatic: false);

    internal void Run(DisplayLayout requested, bool automatic)
    {
        var desired = displays.Prepare(requested);
        var previous = displays.Capture();
        if (automatic && Array.Exists(previous.Displays, d => desired.Find(d.Key) == null))
        {
            throw new InvalidOperationException("別の画面が有効になったため、自動復元を中止しました。");
        }

        DisplayLayout? beforeEffects = null;
        var committing = false;
        try
        {
            beforeEffects = displays.Apply(desired, persist: false);
            displays.SetEffects(desired, beforeEffects);
            committing = true;
            var active = displays.Apply(desired, persist: true);
            displays.SetEffects(desired, active);
        }
        catch (Exception error)
        {
            Restore(previous, beforeEffects, committing, error.Message);
            throw new InvalidOperationException($"直前の構成に戻しました。{error.Message}", error);
        }
    }

    private void Restore(DisplayLayout previous, DisplayLayout? beforeEffects, bool committing, string reason)
    {
        try
        {
            try
            {
                // 一時的に有効にした画面の拡大率と HDR は、経路を無効にする前に戻す。
                if (beforeEffects != null)
                {
                    displays.SetEffects(beforeEffects, displays.Capture());
                }
            }
            finally
            {
                // 付随設定の復元に失敗しても、元の画面を使えるように戻す。
                var active = displays.Apply(previous, persist: committing);
                displays.SetEffects(previous, active);
            }
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"{reason}\n直前の構成を復元できませんでした。Windows のディスプレイ設定を確認してください。\n{error.Message}", error);
        }
    }
}
