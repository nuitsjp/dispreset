using DisPreset.Windows;

namespace DisPreset.UnitTests;

internal static class TestLayout
{
    internal const string MonitorKey = "monitor-a";
    internal const string MonitorName = "モニター A";

    internal static DisplayLayout Single(int width) =>
        new(
            [
                new DisplayInfo
                {
                    Key = MonitorKey,
                    Name = MonitorName,
                    Path = new DisplayPath
                    {
                        SourceAdapter = 10,
                        TargetAdapter = 10,
                        TargetId = 2,
                        TargetIndex = 1,
                        Frequency = 60,
                        Divisor = 1,
                        Rotation = 1,
                        Flags = 1,
                    },
                    Scale = 125,
                    Hdr = true,
                },
            ],
            [
                new DisplayMode { Kind = 1, Adapter = 10, Width = width, Height = 1_080 },
                new DisplayMode { Kind = 2, Adapter = 10, Id = 2 },
            ]);
}
