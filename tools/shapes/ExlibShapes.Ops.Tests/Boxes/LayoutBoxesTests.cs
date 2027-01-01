using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Assets;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Boxes;

public sealed class LayoutBoxesTests : IDisposable {
  private const string Layout = "assets/demo/layouts/lathe.json";

  private const string Text = """
    {
      "schema": 1,
      "controls": [
        {"id": "foot", "kind": "control"},
        {"id": "arm", "kind": "control"}
      ],
      "stages": [
        {"name": "base", "elements": ["Base"]},
        {"name": "two-b", "elements": ["Wing"]},
        {"name": "c", "elements": ["Lid"]}
      ],
      "cells": [
        {
          "at": [0, 0, 0],
          "collision": [
            {"box": [1, 0, 0, 5, 4, 4]},
            {"box": [6.5, 0.0, 0, 9, 4, 4], "stage": "two-b"}
          ],
          "selection": [
            {"box": [6.5, 0.0, 0, 9, 4, 4], "stage": "two-b"},
            {"box": [1, 0, 0, 5, 4, 4]},
            {"box": [0, 8, 0, 2, 9, 2]}
          ],
          "particle": [
            {"box": [1, 0, 0, 5, 4, 4]},
            {"box": [6.5, 0.0, 0, 9, 4, 4], "stage": "two-b"}
          ],
          "controls": [
            {"id": "foot", "box": {"box": [1, 0, 0, 5, 4, 4]}},
            {"id": "foot", "box": {"box": [3, 3, 3, 4, 4, 4]}}
          ],
          "doors": [
            {"control": "foot", "shut": [[10, 0, 0, 12, 2, 2]], "open": [], "opening": []}
          ]
        },
        {"at": [0, 1, 0], "collision": [], "selection": []},
        {"at": [1, 0, 0], "emptied": true},
        {"at": [2, 0, 0], "pinned": true, "collision": [{"box": [0, 0, 0, 16, 8, 16]}]}
      ]
    }

    """;

  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-box-" + Guid.NewGuid().ToString("N")
  );
  private string _out = "";
  private string _err = "";

  public LayoutBoxesTests() {
    Write("modinfo.json", "{\"modid\": \"demo\"}");
    Write("assets/demo/lang/en.json", "{}");
    Write(Layout, Text);
    Blocktype("base", "two-b", "c");
    Write("tests/T.cs", "class T { string L = \"demo:lathe\"; }\n");
    Write("src/S.cs", "class S { string L = \"demo:lathe\"; }\n");
  }

  public void Dispose() => Directory.Delete(_root, true);

  private void Blocktype(params string[] stages) =>
    Write(
      "assets/demo/blocktypes/lathe.json",
      "{\n  \"code\": \"lathe\",\n"
        + "  \"attributes\": {\"layout\": \"demo:lathe\"},\n"
        + "  \"entityBehaviors\": [{\"name\": \"ExRightClickConstructable\", \"properties\": {\"stages\": ["
        + string.Join(", ", stages.Select(s => $"{{\"name\": \"{s}\"}}"))
        + "]}}]\n}\n"
    );

  private void Write(string relative, string text) {
    string path = Path.Combine(_root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
  }

  private string Read(string relative = Layout) =>
    File.ReadAllText(Path.Combine(_root, relative));

  private JObject Cell(int i = 0) =>
    (JObject)JObject.Parse(Read())["cells"]![i]!;

  private static string List(JToken? list) =>
    string.Join(
      " ",
      (list as JArray ?? []).Select(e =>
        string.Join(
          ",",
          ((e["box"] is JObject held ? held["box"] : e["box"])!).Select(v =>
            (double)v
          )
        )
      )
    );

  private int Run(params string[] args) {
    var output = new StringWriter { NewLine = "\n" };
    var error = new StringWriter { NewLine = "\n" };
    int code = AssetCli.Run(
      ["box", args[0], Layout, .. args[1..]],
      output,
      error,
      null,
      _root
    );
    _out = output.ToString();
    _err = error.ToString();
    return code;
  }

  private void Ok(params string[] args) =>
    Assert.True(Run(args) == 0, _err + _out);

  [Fact]
  public void ListNamesEveryBoxByItsListInTheFile() {
    Ok("list", "--cell", "0,0,0");
    Assert.Equal(
      """
      0,0,0/collision/0  1,0,0,5,4,4  control foot
      0,0,0/selection/1  1,0,0,5,4,4  control foot
      0,0,0/collision/1  6.5,0.0,0,9,4,4  stage two-b-
      0,0,0/selection/0  6.5,0.0,0,9,4,4  stage two-b-
      0,0,0/selection/2  0,8,0,2,9,2
      0,0,0/controls/foot/0  1,0,0,5,4,4  control foot
      0,0,0/controls/foot/1  3,3,3,4,4,4  control foot
      0,0,0/doors/foot/shut/0  10,0,0,12,2,2  control foot
      0,0,0/particle/0  1,0,0,5,4,4
      0,0,0/particle/1  6.5,0.0,0,9,4,4  stage two-b-

      """,
      _out
    );
    Ok("list");
    Assert.Contains("stage  two-b  /stages/1\n", _out);
    Ok("list", "--stage", "base");
    Assert.DoesNotContain("collision/1", _out);
    Assert.Contains("0,0,0/collision/0 ", _out);
  }

  [Fact]
  public void MoveCarriesEveryListTheBoxStandsInAndGoesBack() {
    Ok("move", "0,0,0/selection/1", "--by", "0,1,0");
    Assert.Equal("1,1,0,5,5,4 6.5,0,0,9,4,4", List(Cell()["collision"]));
    Assert.Equal(
      "6.5,0,0,9,4,4 1,1,0,5,5,4 0,8,0,2,9,2",
      List(Cell()["selection"])
    );
    Assert.Equal("1,1,0,5,5,4 6.5,0,0,9,4,4", List(Cell()["particle"]));
    Assert.Equal("1,1,0,5,5,4 3,3,3,4,4,4", List(Cell()["controls"]));
    Assert.Contains(
      "changed  assets/demo/layouts/lathe.json  /cells/0/collision/0/box  [1, 0, 0, 5, 4, 4] -> [1, 1, 0, 5, 5, 4]",
      _out
    );
    Assert.Contains(
      "see  assets/demo/blocktypes/lathe.json:3  \"attributes\"",
      _out
    );
    Assert.Contains("see  tests/T.cs:1  ", _out);
    Assert.DoesNotContain("src/S.cs", _out);
    Ok("move", "0,0,0/collision/0", "--by", "0,-1,0");
    Assert.Equal(Text, Read());
  }

  [Fact]
  public void AFractionBoxKeepsItsSpellingOverAMoveAndBack() {
    Ok("move", "0,0,0/collision/1", "--by", "1,1,0");
    Assert.Contains("[7.5, 1.0, 0, 10, 5, 4]", Read());
    Ok("move", "0,0,0/collision/1", "--by", "-1,-1,0");
    Assert.Equal(Text, Read());
  }

  [Fact]
  public void MoveOfACellTakesAllButTheDoors() {
    Ok("move", "--cell", "0,0,0", "--by", "1,0,0");
    Assert.Equal("2,0,0,6,4,4 7.5,0,0,10,4,4", List(Cell()["collision"]));
    Assert.Equal("2,0,0,6,4,4 4,3,3,5,4,4", List(Cell()["controls"]));
    Assert.Equal(
      "10,0,0,12,2,2",
      string.Join(",", Cell()["doors"]![0]!["shut"]![0]!.Values<int>())
    );
    Assert.Contains("door boxes stay: use asset set\n", _out);
    Ok("move", "--cell", "0,0,0", "--by", "-1,0,0");
    Assert.Equal(Text, Read());
  }

  [Fact]
  public void SetTakesSixNumbersOrFacesInAnyOrder() {
    Ok("set", "0,0,0/selection/2", "0,8,0,3,9,2");
    Assert.Equal("0,8,0,3,9,2", List(Cell()["selection"]).Split(' ')[2]);
    Ok("set", "0,0,0/selection/2", "--face", "x1=5", "--face=x2=8");
    Assert.Equal("5,8,0,8,9,2", List(Cell()["selection"]).Split(' ')[2]);
    string before = Read();
    Assert.Equal(1, Run("set", "0,0,0/selection/2", "--face", "x1=8"));
    Assert.Contains("x1 must stay below x2", _err);
    Assert.Equal(before, Read());
  }

  [Fact]
  public void AddPutsTheBoxAtTheEndOfItsList() {
    Ok("add", "0,0,0", "collision", "2,2,2,3,3,3", "--stage", "two-b-c");
    Assert.EndsWith(" 2,2,2,3,3,3", List(Cell()["collision"]));
    Assert.Equal("two-b", (string?)Cell()["collision"]![2]!["stage"]);
    Assert.Equal("c", (string?)Cell()["collision"]![2]!["until"]);
    Assert.EndsWith(" 2,2,2,3,3,3", List(Cell()["particle"]));
    Assert.Equal(3, Cell()["selection"]!.Count());
    Ok("add", "0,0,0", "selection", "4,4,4,5,5,5", "--stage", "two-b");
    Assert.EndsWith(" 4,4,4,5,5,5", List(Cell()["selection"]));
    Assert.Equal("two-b", (string?)Cell()["selection"]![3]!["stage"]);
    Assert.Equal(3, Cell()["particle"]!.Count());
    Ok("add", "0,1,0", "control:foot", "1,1,1,2,2,2");
    Assert.Equal("1,1,1,2,2,2", List(Cell(1)["controls"]));
    Assert.Equal("foot", (string?)Cell(1)["controls"]![0]!["id"]);
    Assert.Null(Cell(1)["pinned"]);
  }

  [Fact]
  public void AnEmptiedCellLosesItsMarkWithItsFirstBox() {
    Ok("add", "1,0,0", "collision", "0,0,0,4,4,4");
    Assert.Null(Cell(2)["emptied"]);
    Assert.Equal("0,0,0,4,4,4", List(Cell(2)["collision"]));
    Assert.Empty((JArray)Cell(2)["selection"]!);
  }

  // Fails when a refit's box takes the mark of an emptied cell, is not read back beside it, or a base box leaves the mark.
  [Fact]
  public void AnEmptiedCellKeepsItsMarkBesideARefitsBoxes() {
    Write(
      Layout,
      Text.Replace(
        "{\"name\": \"c\", \"elements\": [\"Lid\"]}",
        "{\"name\": \"c\", \"elements\": [\"Lid\"]}, {\"name\": \"demo:hood/on\", \"elements\": [\"Hood\"]}"
      )
    );
    string blocktype = "assets/demo/blocktypes/lathe.json";
    Write(
      blocktype,
      Read(blocktype)
        .Replace(
          "\"properties\": {",
          "\"properties\": {\"refits\": [{\"name\": \"demo:hood\", \"stages\": [{\"name\": \"on\"}]}], "
        )
    );
    Ok("add", "1,0,0", "collision", "0,0,0,4,4,4", "--stage", "demo:hood/on");
    Ok("add", "1,0,0", "collision", "0,4,0,4,8,4", "--stage", "demo:hood/on");
    Assert.True((bool?)Cell(2)["emptied"]);
    Assert.Equal("0,0,0,4,4,4 0,4,0,4,8,4", List(Cell(2)["collision"]));
    BoxDoc doc = LayoutDoc.Read(JObject.Parse(Read()), null);
    JObject written = LayoutDoc.CellJson(
      doc.Cells[doc.IndexOf(1, 0, 0)],
      doc.Stages!,
      Cell(2)
    );
    Assert.True((bool?)written["emptied"]);
    Assert.Equal(List(Cell(2)["collision"]), List(written["collision"]));
    Ok("add", "1,0,0", "collision", "0,8,0,4,9,4");
    Assert.Null(Cell(2)["emptied"]);
    Assert.Equal(3, Cell(2)["collision"]!.Count());
  }

  [Fact]
  public void ASelectionAddedWhereNoneIsListedKeepsTheDerivedOnes() {
    Ok("add", "2,0,0", "selection", "0,8,0,2,9,2");
    Assert.Equal("0,0,0,16,8,16 0,8,0,2,9,2", List(Cell(3)["selection"]));
    Assert.True((bool)Cell(3)["pinned"]!);
  }

  [Fact]
  public void AMoveWhereNoSelectionIsListedAddsNone() {
    Ok("move", "2,0,0/collision/0", "--by", "0,1,0");
    Assert.Null(Cell(3)["selection"]);
  }

  [Fact]
  public void RemoveTakesTheBoxOutOfEveryListWithItsCommaAndLine() {
    Ok("remove", "0,0,0/collision/0");
    Assert.Equal("6.5,0,0,9,4,4", List(Cell()["collision"]));
    Assert.Equal("6.5,0,0,9,4,4 0,8,0,2,9,2", List(Cell()["selection"]));
    Assert.Equal("6.5,0,0,9,4,4", List(Cell()["particle"]));
    Assert.Equal("3,3,3,4,4,4", List(Cell()["controls"]));
    Ok("remove", "0,0,0/controls/foot");
    Assert.Null(Cell()["controls"]);
  }

  [Theory]
  [InlineData(1, "set", "0,0,0/doors/foot/shut/0", "0,0,0,1,1,1")]
  [InlineData(1, "remove", "0,0,0/particle/0", null)]
  [InlineData(1, "move", "0,0,0/collision/0", "--by=0.5,0,0")]
  [InlineData(2, "remove", "0,0,0/collision/7", null)]
  [InlineData(2, "remove", "0,0,0/controls/foot", null)]
  [InlineData(2, "add", "5,0,0", "collision")]
  public void ARefusedOrUnknownAddressWritesNothing(
    int code,
    string verb,
    string address,
    string? more
  ) {
    string[] args =
      verb == "add" ? [verb, address, more!, "0,0,0,1,1,1"]
      : more == null ? [verb, address]
      : [verb, address, more];
    Assert.Equal(code, Run(args));
    Assert.Equal(Text, Read());
  }

  [Theory]
  [InlineData("control:nothing", "base")]
  [InlineData("collision", "nothing")]
  public void AnUnknownControlOrStageIsWrongUsage(string list, string stage) {
    Assert.Equal(2, Run("add", "0,0,0", list, "0,0,0,1,1,1", "--stage", stage));
    Assert.Equal(Text, Read());
  }

  [Fact]
  public void AMoveTheBlocktypeRefusesWritesNothing() {
    Blocktype("base", "two-b", "c", "more");
    Assert.Equal(1, Run("move", "0,0,0/collision/0", "--by", "1,0,0"));
    Assert.Contains("stage 'more' of the definition has no entry", _err);
    Assert.Equal(Text, Read());
  }

  [Fact]
  public void DryRunPrintsTheChangeAndWritesNothing() {
    Ok("move", "0,0,0/collision/0", "--by", "1,0,0", "--dry-run");
    Assert.Contains("changed  ", _out);
    Assert.Equal(Text, Read());
  }
}
