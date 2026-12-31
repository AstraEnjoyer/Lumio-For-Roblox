using System.Globalization;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Machy.Desktop.Services;

internal sealed record WidgetReading(string Caption, string Value, string Detail);

internal static class WidgetReadings
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AC, Flag, Percent, Saver;
        public uint Remaining, Full;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    internal static WidgetReading Battery()
    {
        if (!OperatingSystem.IsWindows() || !GetSystemPowerStatus(out var status))
            return new("Battery", "Unavailable", "Power status unknown");
        if (status.Flag != 255 && (status.Flag & 128) != 0)
            return new("Device power", "No battery", "Plugged in");
        string power = status.Flag != 255 && (status.Flag & 8) != 0 ? "Charging" :
            status.AC == 1 ? "Plugged in" : status.Saver == 1 ? "Battery saver" : "On battery";
        string detail = status.Remaining is 0 or uint.MaxValue ? "No time estimate" :
            $"{status.Remaining / 3600} h {status.Remaining % 3600 / 60} min remaining";
        return new(power, status.Percent <= 100 ? $"{status.Percent}%" : "Unknown", detail);
    }

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };

    // Only the city explicitly saved in Weather settings is sent for geocoding.
    internal static async Task<WidgetReading> Weather(string city, bool fahrenheit, CancellationToken token,
        HttpClient? client = null)
    {
        if (string.IsNullOrWhiteSpace(city)) return new("Weather", "Set a city", "Open widget settings");
        client ??= Client;
        var lookup = "https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(city);
        var places = await client.GetFromJsonAsync<JsonElement>(lookup, token);
        if (!places.TryGetProperty("results", out var found) || found.GetArrayLength() == 0)
            return new("Weather", "City not found", "Try a nearby city");
        var place = found[0];
        double lat = place.GetProperty("latitude").GetDouble(), lon = place.GetProperty("longitude").GetDouble();
        var url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}") +
            "&current=temperature_2m,weather_code&temperature_unit=" + (fahrenheit ? "fahrenheit" : "celsius");
        var data = await client.GetFromJsonAsync<JsonElement>(url, token);
        var current = data.GetProperty("current");
        var degrees = current.GetProperty("temperature_2m").GetDouble().ToString("0", CultureInfo.CurrentCulture);
        var condition = current.GetProperty("weather_code").GetInt32() switch
        {
            0 => "Clear", 1 or 2 => "Partly cloudy", 3 => "Overcast", 45 or 48 => "Fog",
            >= 51 and <= 57 => "Drizzle", >= 61 and <= 67 => "Rain",
            >= 71 and <= 77 or 85 or 86 => "Snow", >= 80 and <= 82 => "Showers",
            >= 95 and <= 99 => "Thunderstorms", _ => "Weather"
        };
        return new(place.GetProperty("name").GetString() ?? city, $"{degrees}°{(fahrenheit ? "F" : "C")}  {condition}", "Open-Meteo");
    }
}
