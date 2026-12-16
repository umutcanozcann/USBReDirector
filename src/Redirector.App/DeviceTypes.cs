namespace Redirector.App;

public sealed record DeviceType(string Kind, string Glyph);

/// <summary>
/// USB cihaz türünü (ve haritadaki simgesini) üretici kimliği (VID), ürün adı ve arayüz sınıflarından tahmin eder.
/// Yalnız görüntü içindir; aktarım davranışını etkilemez.
/// </summary>
public static class DeviceTypes
{
    // Telefon üreticileri (VID). Bazıları (Samsung, Apple) bellek/klavye de üretir; arayüz sınıfı önce denetlenir.
    static readonly Dictionary<string, string> PhoneVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["04e8"] = "Samsung", ["05ac"] = "Apple", ["18d1"] = "Google", ["2717"] = "Xiaomi", ["12d1"] = "Huawei",
        ["2a70"] = "OnePlus", ["22b8"] = "Motorola", ["1004"] = "LG", ["0fce"] = "Sony", ["22d9"] = "Oppo",
        ["2d95"] = "Vivo", ["0bb4"] = "HTC", ["19d2"] = "ZTE", ["0e8d"] = "MediaTek", ["1bbb"] = "TCL/Alcatel",
    };

    static bool Has(string text, params string[] words) => words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    public static DeviceType Classify(string vid, string text, IEnumerable<string> interfaces)
    {
        var ifs = string.Join(" | ", interfaces);
        var all = text + " | " + ifs;

        if (Has(all, "webcam", "camera", "kamera", "Video") || Has(text, " cam", "C920", "C922", "C270", "Brio")) return new("Camera", "");
        if (Has(text, "iPad", "Tablet")) return new("Tablet", "");
        if (Has(all, "Android", "iPhone", "Galaxy", "MTP", "ADB", "Phone", "Telefon", "Mobile Device")) return new("Phone", "");
        // Telefon üreticisinin bileşik cihazı: usbipd yalnız "… USB Composite Device" der (ör. Apple 05ac)
        if (vid.Length >= 4 && PhoneVendors.ContainsKey(vid[..4]) && Has(text, "Composite", "Mobile")) return new("Phone", "");
        if (Has(ifs, "Mass Storage") || Has(text, "Mass Storage", "Flash", "UDisk", "Disk", "Storage", "SSD", "Elements", "Portable"))
            return Has(text, "SSD", "HDD", "Elements", "Portable", "Hard", "Disk Drive", "Passport", "Expansion") && !Has(text, "UDisk")
                ? new("Disk", "") : new("USB drive", "");
        if (Has(all, "Printer", "Yazıcı")) return new("Printer", "");
        if (Has(all, "Mouse", "Fare")) return new("Mouse", "");
        if (Has(all, "Keyboard", "Klavye")) return new("Keyboard", "");
        if (Has(all, "Gamepad", "Controller", "Joystick", "Xbox")) return new("Game controller", "");
        if (Has(all, "Audio", "Headset", "Headphone", "Speaker", "Microphone", "Mic ")) return new("Audio", "");
        if (Has(all, "Bluetooth")) return new("Bluetooth", "");
        if (Has(all, "Human Interface", "HID")) return new("Keyboard/mouse", "");
        if (Has(all, "Communications", "CDC", "Serial", "UART", "CH340", "FTDI", "CP210")) return new("Serial port", "");
        // Telefon üreticisinin bileşik cihazı (MTP/ADB çoğu zaman "Vendor Specific" görünür)
        if (vid.Length >= 4 && PhoneVendors.ContainsKey(vid[..4]) && Has(all, "Interface Association", "Vendor Specific", "Image", "Still"))
            return new("Phone", "");
        if (Has(all, "Interface Association")) return new("Composite device", "");
        return new("USB device", "");
    }
}
