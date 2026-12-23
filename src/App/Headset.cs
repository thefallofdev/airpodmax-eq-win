using System.IO;
using AirpodMaxEq.Core;
using Microsoft.Win32;

namespace AirpodMaxEq;

public enum HeadsetState { EngineMissing, NotConnected, EngineNotEnabled, Ready }

/// <summary>Reads (never changes) what Windows and Equalizer APO say about the headphones.</summary>
public sealed record Headset(HeadsetState State, string Detail, string? ConfigFolder, string? InstallFolder)
{
    private const string Devices = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    private const string EndpointName = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string DeviceName = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
    private const string Format = "{f19f064d-082c-4e27-bc73-6882a1bb8e4c},0";

    public static Headset Read()
    {
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var apo = hklm.OpenSubKey(@"SOFTWARE\EqualizerAPO");
        string? config = apo?.GetValue("ConfigPath") as string, install = apo?.GetValue("InstallPath") as string;

        string? id = null, detail = null;
        using (var devices = hklm.OpenSubKey(Devices))
        {
            foreach (string name in devices?.GetSubKeyNames() ?? [])
            {
                using var device = devices!.OpenSubKey(name);
                using var props = device?.OpenSubKey("Properties");
                if (props is null || device!.GetValue("DeviceState") is not 1) continue;
                string label = $"{props.GetValue(EndpointName)} {props.GetValue(DeviceName)}";
                if (!label.Contains(EngineConfig.DevicePattern, StringComparison.OrdinalIgnoreCase)) continue;
                bool usb = label.Contains("USB", StringComparison.OrdinalIgnoreCase);
                if (id is not null && !usb) continue; // Prefer the cable if both are present.
                (id, detail) = (name, Describe(usb, props.GetValue(Format) as byte[]));
            }
        }

        if (config is null || !Directory.Exists(config)) return new(HeadsetState.EngineMissing, detail ?? "", null, null);
        if (id is null) return new(HeadsetState.NotConnected, "", config, install);
        using var enabled = hklm.OpenSubKey($@"SOFTWARE\EqualizerAPO\Child APOs\{id}");
        return new(enabled is null ? HeadsetState.EngineNotEnabled : HeadsetState.Ready, detail!, config, install);
    }

    // The value is a stored WAVEFORMATEXTENSIBLE after an 8-byte header.
    private static string Describe(bool usb, byte[]? f)
    {
        string link = usb ? "USB-C" : "Bluetooth";
        if (f is null || f.Length < 28) return link;
        int rate = BitConverter.ToInt32(f, 12), bits = BitConverter.ToInt16(f, 26);
        return $"{link}  ·  {bits}-bit  ·  {rate / 1000.0:0.#} kHz";
    }
}
