namespace Weather.Wear;

public static class SkyIcons
{
    /// <summary>A one-colour icon for each of Core's sky icon keys, so a watch face can tint it.</summary>
    public static int For(string? icon) => icon switch
    {
        "clear" => Resource.Drawable.ic_sky_clear,
        "clear-night" => Resource.Drawable.ic_sky_clear_night,
        "mostly-clear" or "partly-cloudy" => Resource.Drawable.ic_sky_partly_cloudy,
        "mostly-clear-night" or "partly-cloudy-night" => Resource.Drawable.ic_sky_partly_cloudy_night,
        "cloudy" => Resource.Drawable.ic_sky_cloudy,
        "fog" => Resource.Drawable.ic_sky_fog,
        "drizzle" or "rain" => Resource.Drawable.ic_sky_rain,
        "sleet" => Resource.Drawable.ic_sky_sleet,
        "snow" => Resource.Drawable.ic_sky_snow,
        "storm" => Resource.Drawable.ic_sky_storm,
        _ => Resource.Drawable.ic_sky_none,
    };

    /// <summary>The same icons in their own colours, for the current weather. They must never be tinted.</summary>
    public static int ColorFor(string? icon) => icon switch
    {
        "clear" => Resource.Drawable.ic_sky_color_clear,
        "clear-night" => Resource.Drawable.ic_sky_color_clear_night,
        "mostly-clear" or "partly-cloudy" => Resource.Drawable.ic_sky_color_partly_cloudy,
        "mostly-clear-night" or "partly-cloudy-night" => Resource.Drawable.ic_sky_color_partly_cloudy_night,
        "cloudy" => Resource.Drawable.ic_sky_color_cloudy,
        "fog" => Resource.Drawable.ic_sky_color_fog,
        "drizzle" or "rain" => Resource.Drawable.ic_sky_color_rain,
        "sleet" => Resource.Drawable.ic_sky_color_sleet,
        "snow" => Resource.Drawable.ic_sky_color_snow,
        "storm" => Resource.Drawable.ic_sky_color_storm,
        _ => Resource.Drawable.ic_sky_color_none,
    };
}
