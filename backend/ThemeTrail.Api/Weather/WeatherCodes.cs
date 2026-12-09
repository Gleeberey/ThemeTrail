namespace ThemeTrail.Api.Weather;

/// <summary>Kind of weather, used by the clients to choose an icon.</summary>
public static class WeatherKinds
{
    public const string Clear = "clear";
    public const string PartlyCloudy = "partly-cloudy";
    public const string Cloudy = "cloudy";
    public const string Fog = "fog";
    public const string Drizzle = "drizzle";
    public const string Rain = "rain";
    public const string Snow = "snow";
    public const string Thunderstorm = "thunderstorm";
    public const string Unknown = "unknown";
}

/// <summary>
/// WMO weather interpretation codes as documented by Open-Meteo (https://open-meteo.com/en/docs),
/// translated to Russian for the interface.
/// </summary>
public static class WeatherCodes
{
    private static readonly Dictionary<int, (string Description, string Kind)> Codes = new()
    {
        [0] = ("Ясно", WeatherKinds.Clear),
        [1] = ("Преимущественно ясно", WeatherKinds.Clear),
        [2] = ("Переменная облачность", WeatherKinds.PartlyCloudy),
        [3] = ("Пасмурно", WeatherKinds.Cloudy),
        [45] = ("Туман", WeatherKinds.Fog),
        [48] = ("Туман с изморозью", WeatherKinds.Fog),
        [51] = ("Слабая морось", WeatherKinds.Drizzle),
        [53] = ("Морось", WeatherKinds.Drizzle),
        [55] = ("Сильная морось", WeatherKinds.Drizzle),
        [56] = ("Слабая ледяная морось", WeatherKinds.Drizzle),
        [57] = ("Сильная ледяная морось", WeatherKinds.Drizzle),
        [61] = ("Небольшой дождь", WeatherKinds.Rain),
        [63] = ("Дождь", WeatherKinds.Rain),
        [65] = ("Сильный дождь", WeatherKinds.Rain),
        [66] = ("Слабый ледяной дождь", WeatherKinds.Rain),
        [67] = ("Сильный ледяной дождь", WeatherKinds.Rain),
        [71] = ("Небольшой снег", WeatherKinds.Snow),
        [73] = ("Снег", WeatherKinds.Snow),
        [75] = ("Сильный снегопад", WeatherKinds.Snow),
        [77] = ("Снежные зёрна", WeatherKinds.Snow),
        [80] = ("Небольшой ливень", WeatherKinds.Rain),
        [81] = ("Ливень", WeatherKinds.Rain),
        [82] = ("Сильный ливень", WeatherKinds.Rain),
        [85] = ("Небольшой снегопад", WeatherKinds.Snow),
        [86] = ("Сильный снегопад", WeatherKinds.Snow),
        [95] = ("Гроза", WeatherKinds.Thunderstorm),
        [96] = ("Гроза с небольшим градом", WeatherKinds.Thunderstorm),
        [97] = ("Сильная гроза", WeatherKinds.Thunderstorm),
        [99] = ("Гроза с сильным градом", WeatherKinds.Thunderstorm),
    };

    public static string Describe(int code) => Codes.TryGetValue(code, out var entry) ? entry.Description : "Нет данных о погоде";

    public static string Kind(int code) => Codes.TryGetValue(code, out var entry) ? entry.Kind : WeatherKinds.Unknown;

    public static bool IsKnown(int code) => Codes.ContainsKey(code);
}
