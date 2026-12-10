using System.Globalization;
using System.Net;
using System.Text.Json;
using Weather.Core.Climate;
using Weather.Core.Locations;

namespace Weather.Core.Tests;

public class LocationAndClimateTests
{
    [Theory]
    [InlineData("04086", true)]
    [InlineData("4086", false)]
    [InlineData("040860", false)]
    [InlineData("0408a", false)]
    public void ValidatesZipFormat(string zip, bool expected)
    {
        Assert.Equal(expected, LocationResolver.IsValidZip(zip));
    }

    [Fact]
    public async Task DefaultZipNeedsNoLookup()
    {
        var http = StubHttp.Json(_ => throw new InvalidOperationException("No request expected."));
        var resolver = new LocationResolver(http, new WeatherCache(), TestData.Options());

        Assert.Equal(TestData.Topsham, await resolver.ResolveAsync("04086"));
    }

    [Fact]
    public async Task LooksUpOtherZipsWithTheirTimeZone()
    {
        var http = StubHttp.Json(url => url.Contains("zippopotam")
            ? """{"places":[{"place name":"Boulder","longitude":"-105.2851","latitude":"40.0172","state abbreviation":"CO"}]}"""
            : """{"timezone":"America/Denver"}""");
        var resolver = new LocationResolver(http, new WeatherCache(), TestData.Options());

        var location = await resolver.ResolveAsync("80302");

        Assert.Equal("Boulder", location.Place);
        Assert.Equal("CO", location.State);
        Assert.Equal("America/Denver", location.TimeZoneId);
    }

    [Fact]
    public async Task UnknownZipThrowsNotFound()
    {
        var http = new StubHttp(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var resolver = new LocationResolver(http, new WeatherCache(), TestData.Options());

        await Assert.ThrowsAsync<LocationNotFoundException>(() => resolver.ResolveAsync("00000"));
    }

    [Fact]
    public async Task UsesTheNearestActiveStationThatHasNormals()
    {
        // Closest first: no normals, highs only, closed (as Brunswick is), too new, then Durham, which qualifies.
        var http = StubHttp.Json(url => url.EndsWith("MultiStnData")
            ? """
            {"data":[
              {"meta":{"ll":[-69.96,43.93],"sids":["CLOSEST 2"],"name":"NO DATA","valid_daterange":[["1900-01-01","2026-10-29"],["1900-01-01","2026-10-29"],[],[]]},"data":["50","30","M","M"]},
              {"meta":{"ll":[-69.965,43.928],"sids":["HIGHS 2"],"name":"HIGHS ONLY","valid_daterange":[["1900-01-01","2026-10-29"],["1900-01-01","2026-10-29"],[],[]]},"data":["50","30","55","M"]},
              {"meta":{"ll":[-69.93333,43.9],"sids":["14611 1"],"name":"BRUNSWICK","valid_daterange":[["1945-02-01","2010-01-31"],["1945-02-01","2010-01-31"],[],[]]},"data":["M","M","53","36"]},
              {"meta":{"ll":[-69.86,43.93],"sids":["170409 2"],"name":"BATH","valid_daterange":[["2000-01-01","2026-10-29"],["2000-01-01","2026-10-29"],[],[]]},"data":["50","30","51","31"]},
              {"meta":{"ll":[-70.0963,43.9996],"sids":["172048 2"],"name":"DURHAM","valid_daterange":[["1994-09-01","2026-10-29"],["1994-09-01","2026-10-29"],[],[]]},"data":["50","30","50","30"]}
            ]}
            """
            : """{"data":[["2026-10-30","50","30"],["2026-10-31","49","M"]]}""");
        var cache = new WeatherCache();
        var options = TestData.Options();
        var normals = new AcisClimateNormals(http, cache, new ClimateStations(http, cache, options), options);

        var result = await normals.GetAsync(TestData.Topsham, new DateOnly(2026, 10, 30), new DateOnly(2026, 10, 31), default);

        Assert.Equal("DURHAM", result.Station);
        Assert.Equal(50, result.HighsF[new DateOnly(2026, 10, 30)]);
        Assert.Equal(30, result.LowsF[new DateOnly(2026, 10, 30)]);
        Assert.False(result.LowsF.ContainsKey(new DateOnly(2026, 10, 31)));

        // The search asks for both normals and each station's period of record.
        var search = await http.Requests[0].Content!.ReadAsStringAsync();
        Assert.Contains("mint", search);
        Assert.Contains("valid_daterange", search);

        // With no official site, it searches once more for one before settling on Durham.
        Assert.Equal(2, http.Requests.Count(request => request.RequestUri!.AbsolutePath.EndsWith("MultiStnData")));
        var normalsRequest = await http.Requests.Last().Content!.ReadAsStringAsync();
        Assert.Contains("172048 2", normalsRequest);
        Assert.Contains("mint", normalsRequest);
    }

    private const string DurhamJson =
        """{"meta":{"ll":[-70.0963,43.9996],"sids":["172048 2","USC00172048 6"],"name":"DURHAM","valid_daterange":[["1994-09-01","2026-12-09"],["1994-09-01","2026-12-09"],[],[]]},"data":["40","20","37","19"]}""";

    private static async Task<string> ChooseAsync(params string[] stations) => (await SearchAsync(stations)).Name;

    // Like ACIS, each search returns only the stations inside its bbox, so the search widens as it would.
    private static async Task<(string Name, int Searches)> SearchAsync(params string[] stations)
    {
        var http = new StubHttp(request =>
        {
            var body = request.RequestUri!.AbsolutePath.EndsWith("MultiStnData")
                ? $$"""{"data":[{{string.Join(",", stations.Where(station => InBox(station, request)))}}]}"""
                : """{"data":[["2026-12-10","40","24"]]}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        });
        var cache = new WeatherCache();
        var options = TestData.Options();
        var normals = new AcisClimateNormals(http, cache, new ClimateStations(http, cache, options), options);
        var day = new DateOnly(2026, 12, 10);
        var name = (await normals.GetAsync(TestData.Topsham, day, day, default)).Station;
        return (name, http.Requests.Count(request => request.RequestUri!.AbsolutePath.EndsWith("MultiStnData")));
    }

    private static bool InBox(string station, HttpRequestMessage request)
    {
        var bbox = JsonDocument.Parse(request.Content!.ReadAsStringAsync().Result).RootElement
            .GetProperty("bbox").GetString()!.Split(',')
            .Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        var ll = JsonDocument.Parse(station).RootElement.GetProperty("meta").GetProperty("ll");
        var (longitude, latitude) = (ll[0].GetDouble(), ll[1].GetDouble());
        return longitude >= bbox[0] && latitude >= bbox[1] && longitude <= bbox[2] && latitude <= bbox[3];
    }

    // An official site about 39 miles due east of Topsham: 39 / 69 degrees of latitude, widened for longitude.
    private static readonly string EastOfficialJson = string.Create(
        CultureInfo.InvariantCulture,
        $$"""{"meta":{"ll":[{{TestData.Topsham.Longitude + (39.0 / 69 / Math.Cos(TestData.Topsham.Latitude * Math.PI / 180))}},{{TestData.Topsham.Latitude}}],"sids":["99999 1"],"name":"EAST AIRPORT","valid_daterange":[["1940-01-01","2026-12-09"],["1940-01-01","2026-12-09"],[],[]]},"data":["41","25","40","24"]}""");

    [Fact]
    public async Task SearchesWiderForAnOfficialSiteDueEastWithinRange()
    {
        // Durham is in the first box. The airport is only in the second, which must reach 40 miles east
        // even though a degree of longitude is about 50 miles here.
        var (name, searches) = await SearchAsync(DurhamJson, EastOfficialJson);

        Assert.Equal("EAST AIRPORT", name);
        Assert.Equal(2, searches);
    }

    [Fact]
    public async Task StopsWithTheNearestStationOnceTheSearchPassesFortyMiles()
    {
        var (name, searches) = await SearchAsync(DurhamJson);

        Assert.Equal("DURHAM", name);
        Assert.Equal(2, searches);
    }

    [Fact]
    public async Task AnOfficialSiteInTheFirstBoxNeedsNoSecondSearch()
    {
        var (name, searches) = await SearchAsync(
            DurhamJson,
            """{"meta":{"ll":[-70.30443,43.64244],"sids":["14764 1"],"name":"PORTLAND JETPORT","valid_daterange":[["1940-11-07","2026-12-09"],["1940-11-07","2026-12-09"],[],[]]},"data":["41","25","40","24"]}""");

        Assert.Equal("PORTLAND JETPORT", name);
        Assert.Equal(1, searches);
    }

    [Fact]
    public async Task PrefersAnOfficialNwsSiteWithinRange()
    {
        // Portland Jetport is farther than Durham, but it's a first-order station with records since 1940.
        var name = await ChooseAsync(
            DurhamJson,
            """{"meta":{"ll":[-70.30443,43.64244],"sids":["14764 1","176905 2","PWM 3"],"name":"PORTLAND JETPORT","valid_daterange":[["1940-11-07","2026-12-09"],["1940-11-07","2026-12-09"],[],[]]},"data":["41","25","40","24"]}""");

        Assert.Equal("PORTLAND JETPORT", name);
    }

    [Fact]
    public async Task AnAirportWithFewerThanFiftyYearsIsNotOfficial()
    {
        var name = await ChooseAsync(
            DurhamJson,
            """{"meta":{"ll":[-69.71139,43.96387],"sids":["94623 1","IWI 3"],"name":"WISCASSET AP","valid_daterange":[["1996-07-01","2026-12-09"],["1996-07-01","2026-12-09"],[],[]]},"data":["41","22","40","22"]}""");

        Assert.Equal("DURHAM", name);
    }

    [Fact]
    public async Task AnOfficialSiteOutOfRangeLosesToTheNearestStation()
    {
        // Bangor is about 95 miles from Topsham.
        var name = await ChooseAsync(
            DurhamJson,
            """{"meta":{"ll":[-68.8186,44.7978],"sids":["14606 1","BGR 3"],"name":"BANGOR INTL AP","valid_daterange":[["1925-01-01","2026-12-09"],["1925-01-01","2026-12-09"],[],[]]},"data":["35","17","34","17"]}""");

        Assert.Equal("DURHAM", name);
    }
}
