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

    public static string? For(ProviderCurrent current, IReadOnlyList<ProviderHour> hourly)
    {
        if (!WeatherCodes.IsKnown(current.WeatherCode)) return null;

        var next = hourly.Take(LookAheadHours).ToList();
        var kinds = next.Select(h => WeatherCodes.Kind(h.WeatherCode)).Prepend(WeatherCodes.Kind(current.WeatherCode)).ToList();

        if (kinds.Contains(WeatherKinds.Thunderstorm))
            return "Ожидается гроза: прогулку лучше перенести или держаться рядом с укрытием.";

        var wet = kinds.Any(k => k is WeatherKinds.Rain or WeatherKinds.Drizzle or WeatherKinds.Snow)
                  || next.Any(h => h.PrecipitationProbability >= LikelyPrecipitationPercent)
                  || current.PrecipitationProbability >= LikelyPrecipitationPercent;
        if (wet)
            return kinds.Contains(WeatherKinds.Snow)
                ? "Возможен снег: выбирайте нескользкую обувь и тёплую одежду."
                : "Вероятны осадки: возьмите зонт или непромокаемую куртку.";

        if (current.WindSpeed >= StrongWindKmh)
            return "Сильный ветер: будьте осторожны на мостах и открытых площадях.";
        if (current.ApparentTemperature <= VeryColdCelsius)
            return "Очень холодно: оденьтесь теплее и планируйте остановки в помещениях.";
        if (current.ApparentTemperature >= HotCelsius)
            return "Жарко: возьмите воду и выбирайте тенистые улицы.";
        if (WeatherCodes.Kind(current.WeatherCode) == WeatherKinds.Fog)
            return "Туман: видимость может быть ограничена.";

        return "Осадков в ближайшие часы не ожидается: хорошее время для прогулки.";
    }
}
