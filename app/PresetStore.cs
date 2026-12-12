using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace DisPreset;

[DataContract]
public sealed class Preset
{
    [DataMember(IsRequired = true)] public string Name { get; private set; }
    [DataMember(IsRequired = true)] public DisplayLayout Layout { get; private set; }

    internal Preset(string name, DisplayLayout layout)
    {
        Name = name.Trim();
        Layout = layout;
    }
}

internal sealed class PresetStore(string file)
{
    internal const int NameLimit = 48;
    private readonly DataContractJsonSerializer _serializer = new(typeof(Preset[]));
    internal IReadOnlyList<Preset> Items { get; private set; } = Array.Empty<Preset>();

    private string RestoreFile => Path.ChangeExtension(file, "autorestore.json");

    internal bool AutoRestoreEnabled
    {
        get => !File.Exists(RestoreFile) || File.ReadAllText(RestoreFile) == "true";
        set
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(RestoreFile, value ? "true" : "false");
        }
    }

    internal void Load()
    {
        if (!File.Exists(file))
        {
            return;
        }

        using var input = File.OpenRead(file);
        var items = (Preset[]?)_serializer.ReadObject(input);
        if (items == null || Array.Exists(items, p => p?.Layout == null || !ValidName(p.Name)) ||
            items.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length)
        {
            throw new InvalidDataException("プリセットの名前または構成が不正です。");
        }

        Items = items;
    }

    private static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= NameLimit && !name.Any(char.IsControl);

    internal void Put(Preset preset, Preset? previous)
    {
        if (!ValidName(preset.Name))
        {
            throw new InvalidOperationException($"名前を 1～{NameLimit} 文字で入力してください。");
        }

        if (Items.Any(p => p != previous && string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("同じ名前のプリセットがあります。別の名前を入力してください。");
        }

        var items = Items.ToList();
        if (previous == null)
        {
            items.Add(preset);
        }
        else
        {
            items[items.IndexOf(previous)] = preset;
        }

        Save(items.ToArray());
    }

    internal void Remove(Preset preset) => Save(Items.Where(p => p != preset).ToArray());

    private void Save(Preset[] items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        var temp = file + ".tmp";
        using (var output = File.Create(temp))
        {
            _serializer.WriteObject(output, items);
            output.Flush(true);
        }

        if (File.Exists(file))
        {
            File.Replace(temp, file, null);
        }
        else
        {
            File.Move(temp, file);
        }

        Items = items;
    }
}
