using Android.App;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Text.Format;
using AndroidX.Wear.WatchFace.Complications.Data;
using AndroidX.Wear.WatchFace.Complications.Datasource;
using Weather.Core.Phone;

namespace Weather.Wear;

/// <summary>
/// The weather a watch face can show, drawn from what the phone last sent. A source isn't told which slot it
/// fills, so each column has its own class. Besides updates when the phone sends something, the system asks every
/// 10 minutes, so the hours move on and an old reading is dropped while the phone is away.
/// </summary>
public abstract class WeatherSource : ComplicationDataSourceService
{
    protected const string Permission = "com.google.android.wearable.permission.BIND_COMPLICATION_PROVIDER";
    protected const string Action = "android.support.wearable.complications.ACTION_COMPLICATION_UPDATE_REQUEST";
    protected const string TypesKey = "android.support.wearable.complications.SUPPORTED_TYPES";
    protected const string PeriodKey = "android.support.wearable.complications.UPDATE_PERIOD_SECONDS";
    protected const string PeriodSeconds = "600";

    // Faces listed here can show the source without asking for permission first.
    protected const string SafeFacesKey = "android.support.wearable.complications.SAFE_WATCH_FACES";
    protected const string OurFace = "com.mhayes1983.weather.watchface";

    private static readonly Type[] Sources = [typeof(CurrentSource), typeof(Column1Source), typeof(Column2Source), typeof(Column3Source), typeof(Column4Source)];

    public static void UpdateAll(Context context)
    {
        foreach (var source in Sources)
        {
            IComplicationDataSourceUpdateRequester.Create(context, new ComponentName(context, Java.Lang.Class.FromType(source))).RequestUpdateAll();
        }
    }

    protected static IComplicationText Text(string text) => new PlainComplicationText.Builder(text).Build();

    protected MonochromaticImage Image(string? icon) =>
        new MonochromaticImage.Builder(Icon.CreateWithResource(this, SkyIcons.For(icon))!).Build();

    /// <summary>The sky in its own colours, for our face, which draws it untinted. Other faces may prefer the one above.</summary>
    protected SmallImage ColorImage(string? icon) =>
        new SmallImage.Builder(Icon.CreateWithResource(this, SkyIcons.ColorFor(icon))!, SmallImageType.Icon!).Build();

    protected PendingIntent Open() =>
        PendingIntent.GetActivity(this, 0, new Intent(this, typeof(StatusActivity)), PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;

    protected abstract ComplicationData? Build(ComplicationType type, WatchStore store, DateTimeOffset now);

    /// <summary>What the watch face editor shows: a sample, so it looks right before the phone has sent anything.</summary>
    protected abstract ComplicationData? Sample(ComplicationType type);

    public override ComplicationData? GetPreviewData(ComplicationType type) => Sample(type);

    public override async void OnComplicationRequest(ComplicationRequest request, IComplicationRequestListener listener)
    {
        try
        {
            await PhoneData.FillMissingAsync(this);
            listener.OnComplicationData(Build(request.ComplicationType, new WatchStore(this), DateTimeOffset.Now));
        }
        catch (Exception exception)
        {
            // Nothing awaits this method, so an exception leaving it would end the app.
            Android.Util.Log.Warn("WeatherSource", exception.GetType().Name);
        }
    }
}

[Service(Name = "com.mhayes1983.weather.CurrentSource", Exported = true, Label = "Current weather", Icon = "@drawable/ic_sky_partly_cloudy", Permission = Permission)]
[IntentFilter([Action])]
[MetaData(TypesKey, Value = "LONG_TEXT,SHORT_TEXT")]
[MetaData(PeriodKey, Value = PeriodSeconds)]
[MetaData(SafeFacesKey, Value = OurFace)]
public sealed class CurrentSource : WeatherSource
{
    protected override ComplicationData? Build(ComplicationType type, WatchStore store, DateTimeOffset now) =>
        Data(type, WatchDisplay.Current(store.Now, store.Forecast, store.Settings, now));

    protected override ComplicationData? Sample(ComplicationType type) => Data(type, new WatchCurrent("41°", "partly-cloudy", "Partly cloudy", "H 45  L 28"));

    private ComplicationData? Data(ComplicationType type, WatchCurrent current) =>
        type == ComplicationType.LongText
            ? new LongTextComplicationData.Builder(Text(current.Line), Text(current.Description))
                .SetMonochromaticImage(Image(current.Icon))
                .SetSmallImage(ColorImage(current.Icon))
                .SetTapAction(Open())
                .Build()
        : type == ComplicationType.ShortText
            ? new ShortTextComplicationData.Builder(Text(current.Temperature), Text(current.Description))
                .SetMonochromaticImage(Image(current.Icon))
                .SetTapAction(Open())
                .Build()
        : null;
}

public abstract class ColumnSource(int index) : WeatherSource
{
    private static readonly string[] SampleIcons = ["clear", "partly-cloudy", "cloudy", "rain"];

    protected override ComplicationData? Build(ComplicationType type, WatchStore store, DateTimeOffset now) =>
        Data(type, WatchDisplay.ColumnsAt(store.Forecast, store.Settings, now, DateFormat.Is24HourFormat(this))[index]);

    protected override ComplicationData? Sample(ComplicationType type) =>
        Data(type, new WatchColumn($"{9 + index}AM", SampleIcons[index], $"{42 + index}°"));

    private ComplicationData? Data(ComplicationType type, WatchColumn column) =>
        type == ComplicationType.ShortText
            ? new ShortTextComplicationData.Builder(Text(column.Text), Text($"{column.Label} {column.Text}"))
                .SetTitle(Text(column.Label))
                .SetMonochromaticImage(Image(column.Icon))
                .SetTapAction(Open())
                .Build()
            : null;
}

[Service(Name = "com.mhayes1983.weather.Column1Source", Exported = true, Label = "Forecast 1", Icon = "@drawable/ic_sky_clear", Permission = Permission)]
[IntentFilter([Action])]
[MetaData(TypesKey, Value = "SHORT_TEXT")]
[MetaData(PeriodKey, Value = PeriodSeconds)]
[MetaData(SafeFacesKey, Value = OurFace)]
public sealed class Column1Source() : ColumnSource(0);

[Service(Name = "com.mhayes1983.weather.Column2Source", Exported = true, Label = "Forecast 2", Icon = "@drawable/ic_sky_clear", Permission = Permission)]
[IntentFilter([Action])]
[MetaData(TypesKey, Value = "SHORT_TEXT")]
[MetaData(PeriodKey, Value = PeriodSeconds)]
[MetaData(SafeFacesKey, Value = OurFace)]
public sealed class Column2Source() : ColumnSource(1);

[Service(Name = "com.mhayes1983.weather.Column3Source", Exported = true, Label = "Forecast 3", Icon = "@drawable/ic_sky_clear", Permission = Permission)]
[IntentFilter([Action])]
[MetaData(TypesKey, Value = "SHORT_TEXT")]
[MetaData(PeriodKey, Value = PeriodSeconds)]
[MetaData(SafeFacesKey, Value = OurFace)]
public sealed class Column3Source() : ColumnSource(2);

[Service(Name = "com.mhayes1983.weather.Column4Source", Exported = true, Label = "Forecast 4", Icon = "@drawable/ic_sky_clear", Permission = Permission)]
[IntentFilter([Action])]
[MetaData(TypesKey, Value = "SHORT_TEXT")]
[MetaData(PeriodKey, Value = PeriodSeconds)]
[MetaData(SafeFacesKey, Value = OurFace)]
public sealed class Column4Source() : ColumnSource(3);
