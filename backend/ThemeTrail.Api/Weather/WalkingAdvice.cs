namespace ThemeTrail.Api.Weather;

/// <summary>
/// A short, non-binding hint about walking conditions derived from the forecast. It is a convenience for
/// planning, not a safety assessment; the clients present it as such.
/// </summary>
public static class WalkingAdvice
{
    /// <summary>Hours of the forecast (including the current one) that the hint looks at.</summary>
    public const int LookAheadHours = 3;

    public const int LikelyPrecipitationPercent = 60;
    public const double StrongWindKmh = 40;
    public const double VeryColdCelsius = -10;
    public const double HotCelsius = 30;

    /// <summary>Stable codes of the hints, so that clients can show them in their own language.</summary>
    public static class Codes
    {
        public const string Thunderstorm = "thunderstorm";
        public const string Snow = "snow";
        public const string Precipitation = "precipitation";
        public const string StrongWind = "strong-wind";
        public const string VeryCold = "very-cold";
        public const string Hot = "hot";
        public const string Fog = "fog";
        public const string Good = "good";
    }

    private static readonly Dictionary<string, string> RussianTexts = new()
    {
        [Codes.Thunderstorm] = "Ожидается гроза: прогулку лучше перенести или держаться рядом с укрытием.",
        [Codes.Snow] = "Возможен снег: выбирайте нескользкую обувь и тёплую одежду.",
        [Codes.Precipitation] = "Вероятны осадки: возьмите зонт или непромокаемую куртку.",
        [Codes.StrongWind] = "Сильный ветер: будьте осторожны на мостах и открытых площадях.",
        [Codes.VeryCold] = "Очень холодно: оденьтесь теплее и планируйте остановки в помещениях.",
        [Codes.Hot] = "Жарко: возьмите воду и выбирайте тенистые улицы.",
        [Codes.Fog] = "Туман: видимость может быть ограничена.",
        [Codes.Good] = "Осадков в ближайшие часы не ожидается: хорошее время для прогулки.",
    };

    /// <summary>Russian text of a hint code (kept in the API for existing clients).</summary>
    public static string? Text(string? code) => code is not null && RussianTexts.TryGetValue(code, out var text) ? text : null;

    public static string? For(ProviderCurrent current, IReadOnlyList<ProviderHour> hourly) => Text(CodeFor(current, hourly));

    public static string? CodeFor(ProviderCurrent current, IReadOnlyList<ProviderHour> hourly)
    {
        if (!WeatherCodes.IsKnown(current.WeatherCode)) return null;

        var next = hourly.Take(LookAheadHours).ToList();
        var kinds = next.Select(h => WeatherCodes.Kind(h.WeatherCode)).Prepend(WeatherCodes.Kind(current.WeatherCode)).ToList();

        if (kinds.Contains(WeatherKinds.Thunderstorm))
            return Codes.Thunderstorm;

        var wet = kinds.Any(k => k is WeatherKinds.Rain or WeatherKinds.Drizzle or WeatherKinds.Snow)
                  || next.Any(h => h.PrecipitationProbability >= LikelyPrecipitationPercent)
                  || current.PrecipitationProbability >= LikelyPrecipitationPercent;
        if (wet)
            return kinds.Contains(WeatherKinds.Snow) ? Codes.Snow : Codes.Precipitation;

        if (current.WindSpeed >= StrongWindKmh)
            return Codes.StrongWind;
        if (current.ApparentTemperature <= VeryColdCelsius)
            return Codes.VeryCold;
        if (current.ApparentTemperature >= HotCelsius)
            return Codes.Hot;
        if (WeatherCodes.Kind(current.WeatherCode) == WeatherKinds.Fog)
            return Codes.Fog;

        return Codes.Good;
    }
}
