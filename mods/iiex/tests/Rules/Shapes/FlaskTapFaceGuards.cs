using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The taps of the floor, pit and long flask stations in <c>shapetool.json</c> sit at the launder faces their blocks
/// declare.</summary>
public class FlaskTapFaceGuards {
  private const double Tolerance = 1e-4;

  private static readonly string[] Stations = ["floor", "pit", "long"];

  private static IReadOnlyList<LaunderFace> FacesOf(string station) =>
    [
      .. BlockEntitySandStation
        .LaunderFacesOf(
          (
            station switch
            {
              "floor" => CastingCellScenes.RammedFullFloorFlask(),
              "pit" => CastingCellScenes.RammedFullPitFlask(),
              _ => CastingCellScenes.RammedFullLongFlask(),
            }
          )
            .Cell
            .Block
        )
        .Where(f => f.Side is not FeedSide.Right),
    ];

  /// <summary>The disagreements between the station rows' taps and the faces the blocks declare. A tap stands inside the flask's rim, so it is held to the row's sand edge on the face's side, within the face's cell.</summary>
  /// <param name="stations">The <c>stations</c> object of <c>shapetool.json</c>; each row carries <c>sandFrom</c> and <c>sandTo</c> as x, y, z.</param>
  /// <param name="facesOf">A station name to the launder faces of its block placed on the north side, with the first face on its left cell only, the first face's tap being <c>tap</c> and the second's <c>tap2</c>.</param>
  /// <param name="notWritten">The stations allowed to carry no tap.</param>
  /// <returns>One line per tap on no declared face, outside its face's cell or off the cell edge the face looks at, per declared face with no tap at an unlisted station, and per listed station that carries a tap.</returns>
  public static IReadOnlyList<string> Disagreements(
    JObject stations,
    Func<string, IReadOnlyList<LaunderFace>> facesOf,
    IReadOnlyCollection<string> notWritten
  ) {
    var faults = new List<string>();
    foreach (string station in Stations) {
      var row = (JObject)stations[station]!;
      IReadOnlyList<LaunderFace> faces = facesOf(station);
      bool listed = notWritten.Contains(station);
      if (listed && (row["tap"] != null || row["tap2"] != null))
        faults.Add(
          $"{station}: carries a tap, remove it from the not-written list"
        );
      foreach ((string key, int index) in new[] { ("tap", 0), ("tap2", 1) }) {
        if (row[key] is not JArray rect) {
          if (index < faces.Count && !listed)
            faults.Add($"{station}: no {key} for launder face {index}");
          continue;
        }
        if (index >= faces.Count) {
          faults.Add(
            $"{station}.{key}: the block declares {faces.Count} launder faces"
          );
          continue;
        }
        double[] r = [.. rect.Select(v => (double)v)];
        double[] sandFrom =
        [
          .. ((JArray)row["sandFrom"]!).Select(v => (double)v),
        ];
        double[] sandTo = [.. ((JArray)row["sandTo"]!).Select(v => (double)v)];
        LaunderFace face = faces[index];
        double cx = 16 * face.Offset.X;
        double cz = 16 * face.Offset.Z;
        bool inside =
          r[0] >= cx - Tolerance
          && r[2] <= cx + 16 + Tolerance
          && r[1] >= cz - Tolerance
          && r[3] <= cz + 16 + Tolerance;
        bool onEdge = face.Facing.Code switch {
          "north" => Math.Abs(r[1] - sandFrom[2]) < Tolerance,
          "south" => Math.Abs(r[3] - sandTo[2]) < Tolerance,
          "west" => Math.Abs(r[0] - sandFrom[0]) < Tolerance,
          _ => Math.Abs(r[2] - sandTo[0]) < Tolerance,
        };
        if (!inside)
          faults.Add(
            $"{station}.{key}: {rect.ToString(Newtonsoft.Json.Formatting.None)} is outside the cell at ({cx}, {cz})"
          );
        else if (!onEdge)
          faults.Add(
            $"{station}.{key}: {rect.ToString(Newtonsoft.Json.Formatting.None)} is not on the {face.Facing.Code} edge of the sand in the cell at ({cx}, {cz})"
          );
      }
    }
    return faults;
  }

  /// <summary>Fails when a station row's tap or tap2 sits off the launder face of its flask block, or a row is missing one its block declares.</summary>
  [Fact]
  public void Taps_sit_at_the_launder_faces_the_blocks_declare() {
    var settings = JObject.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Mod("iiex"), "shapetool.json"))
    );
    var stations = (JObject)settings["stations"]!;
    Premise.NotEmpty(stations.Properties(), "flask station rows");
    IReadOnlyList<string> faults = Disagreements(
      stations,
      FacesOf,
      FlaskFamilies.TapRowsNotWritten
    );
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  /// <summary>Fails when a flask block's launder faces change: the floor's one on the south, the pit's second on the west, the long flask's second at the far north cell.</summary>
  [Fact]
  public void The_flask_blocks_declare_the_faces_the_taps_are_checked_against() {
    static string Show(IReadOnlyList<LaunderFace> faces) =>
      string.Join(
        "; ",
        faces.Select(f => $"{f.Facing.Code} at {f.Offset.X},{f.Offset.Z}")
      );
    Assert.Equal("south at 0,0", Show(FacesOf("floor")));
    Assert.Equal("south at 0,0; west at 0,0", Show(FacesOf("pit")));
    Assert.Equal("south at 0,0; north at 0,-4", Show(FacesOf("long")));
  }
}
