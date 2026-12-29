using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Casting;
using IronIndustryExpanded.BlockStructures.Casting;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The station entry of a casting job at iiex's flasks: a well-formed entry parses to its fields, and every malformed
/// field is rejected with a reason. Pure parsing, no world involved.
/// </summary>
public class MoldSpecTests {
  private static readonly JobRegistry Stations = CastingStationSeeds.Load();

  private static bool TryParse(
    string mold,
    string station,
    out MoldSpec? spec,
    out string? error
  ) =>
    CastingTestData.TryParse(Obj(mold), station, Stations, out spec, out error);

  private static JsonObject Obj(string json) =>
    new(TestFillings.Declare(JToken.Parse(json)));

  private const string Station = """
    {
      "size": "smallflask",
      "shape": "iiex:casting/smallflask-filling-plate",
      "pieces": 1,
      "cavity": [ { "x1": 3, "y1": 12, "z1": 3, "x2": 13, "y2": 14, "z2": 13 } ]
    }
    """;

  private const string LongStation = """
    {
      "size": "longflask",
      "shape": "iiex:casting/longflask-filling-plate",
      "pieces": 3,
      "cavity": [
        { "x1": 3, "y1": 11, "z1": -12, "x2": 13, "y2": 14, "z2": -4 },
        { "x1": 3, "y1": 11, "z1": -4, "x2": 13, "y2": 14, "z2": 4 },
        { "x1": 3, "y1": 11, "z1": 4, "x2": 13, "y2": 14, "z2": 12 }
      ]
    }
    """;

  private const string SmallBox =
    """{ "x1": 3, "y1": 12, "z1": 3, "x2": 13, "y2": 14, "z2": 13 }""";

  private static string SmallStation(int pieces, string fill) =>
    Station
      .Replace("\"pieces\": 1,", $"\"pieces\": {pieces}, \"fill\": \"{fill}\",")
      .Replace(
        SmallBox,
        string.Join(", ", Enumerable.Repeat(SmallBox, pieces))
      );

  private static string Mold(params string[] stations) =>
    $$"""
      {
        "units": 136,
        "output": { "type": "block", "code": "iiex:casting-mold-ingot" },
        "minPourTemp": 1150,
        "stations": [ {{string.Join(",", stations)}} ]
      }
      """;

  private static readonly string Valid = Mold(Station);

  [Fact]
  public void A_valid_spec_parses_to_its_fields() {
    Assert.True(
      TryParse(Valid, "smallflask", out MoldSpec? spec, out string? error),
      error
    );
    Assert.Null(error);
    Assert.NotNull(spec);
    Assert.Equal("iiex:smallflask", spec!.Station);
    Assert.Equal("iiex:casting/smallflask-filling-plate", spec.Shape);
    Assert.Equal(1, spec.Pieces);
    Assert.Equal(136, spec.Capacity);
    Assert.Single(spec.Cavity);
    Assert.Equal(1150f, spec.MinPourTemp);
    Assert.Equal("iiex:casting-mold-ingot", spec.Output.Code.ToString());
    Assert.Equal(1, spec.Output.Quantity);
  }

  [Fact]
  public void Each_station_entry_gets_its_own_pieces_and_capacity() {
    Assert.True(
      TryParse(Mold(Station), "smallflask", out MoldSpec? small, out _)
    );
    Assert.True(
      TryParse(Mold(LongStation), "longflask", out MoldSpec? lng, out _)
    );

    Assert.Equal(
      (1, 136, 1),
      (small!.Pieces, small.Capacity, small.Output.Quantity)
    );
    Assert.Equal((3, 408, 3), (lng!.Pieces, lng.Capacity, lng.Output.Quantity));
    Assert.Equal("iiex:longflask", lng.Station);
    Assert.Equal("iiex:casting/longflask-filling-plate", lng.Shape);
  }

  [Theory]
  [InlineData("pairs", FillOrder.Pairs)]
  [InlineData("rows", FillOrder.Rows)]
  [InlineData("chain", FillOrder.Chain)]
  // Fails when a fill token parses to another order.
  public void A_fill_token_parses_to_its_order(string token, FillOrder expected) {
    Assert.True(
      TryParse(
        Mold(SmallStation(2, token)),
        "smallflask",
        out MoldSpec? spec,
        out _
      )
    );
    Assert.Equal(expected, spec!.Fill);
  }

  [Fact]
  // Fails when an unknown fill token is accepted.
  public void An_unknown_fill_token_is_refused() {
    Assert.False(
      TryParse(
        Mold(
          Station.Replace(
            "\"pieces\": 1,",
            "\"pieces\": 1, \"fill\": \"spiral\","
          )
        ),
        "smallflask",
        out _,
        out string? error
      )
    );
    Assert.Contains("invalid fill", error!);
  }

  [Fact]
  // Fails when a rows filling is accepted with an odd number of pieces.
  public void A_rows_fill_with_an_odd_number_of_pieces_is_refused() {
    Assert.False(
      TryParse(
        Mold(SmallStation(3, "rows")),
        "smallflask",
        out _,
        out string? error
      )
    );
    Assert.Contains("even number of pieces", error!);
  }

  [Fact]
  public void Zero_pieces_is_refused() {
    Assert.False(
      TryParse(
        Valid.Replace("\"pieces\": 1", "\"pieces\": 0"),
        "smallflask",
        out _,
        out string? error
      )
    );
    Assert.Contains("pieces", error!);
  }

  private static MoldSpec? ParseLong(string station, out string? error) {
    TryParse(Mold(station), "longflask", out MoldSpec? spec, out error);
    return spec;
  }

  [Fact]
  public void A_closed_mould_parses_at_the_long_flask() {
    MoldSpec? spec = ParseLong(
      LongStation.Replace("\"pieces\"", "\"mould\": \"closed\", \"pieces\""),
      out string? error
    );
    Assert.Null(error);
    Assert.Equal(MouldKind.Closed, spec!.Mould);
  }

  [Fact]
  public void A_closed_mould_at_another_size_is_refused() {
    string closedSmall = Station.Replace(
      "\"pieces\"",
      "\"mould\": \"closed\", \"pieces\""
    );
    Assert.NotEqual(Station, closedSmall);
    Assert.False(
      TryParse(Mold(closedSmall), "smallflask", out _, out string? error)
    );
    Assert.Contains("smallflask", error!);
  }

  [Fact]
  public void An_unknown_mould_is_refused() {
    ParseLong(
      LongStation.Replace("\"pieces\"", "\"mould\": \"shell\", \"pieces\""),
      out string? error
    );
    Assert.Contains("mould", error!);
  }

  [Fact]
  public void Mould_defaults_to_open_and_share_to_zero() {
    MoldSpec? spec = ParseLong(LongStation, out string? error);
    Assert.Null(error);
    Assert.Equal(MouldKind.Open, spec!.Mould);
    Assert.Equal(0, spec.Share);
  }

  [Fact]
  public void A_declared_share_parses_in_units() {
    MoldSpec? spec = ParseLong(
      LongStation.Replace("\"pieces\"", "\"share\": 46, \"pieces\""),
      out string? error
    );
    Assert.Null(error);
    Assert.Equal(46, spec!.Share);
  }

  [Fact]
  public void A_negative_share_is_refused() {
    ParseLong(
      LongStation.Replace("\"pieces\"", "\"share\": -1, \"pieces\""),
      out string? error
    );
    Assert.Contains("share", error!);
  }

  [Fact]
  public void An_empty_shape_is_rejected() {
    string bad = Valid.Replace(
      "\"shape\": \"iiex:casting/smallflask-filling-plate\"",
      "\"shape\": \"\""
    );
    Assert.NotEqual(Valid, bad);
    Assert.False(
      TryParse(bad, "smallflask", out MoldSpec? spec, out string? error)
    );
    Assert.Null(spec);
    Assert.Contains("shape", error!);
  }
}
