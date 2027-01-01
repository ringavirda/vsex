using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Shapes.Checks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Tests;

/// <summary>The layout rules of this tool and of exlib's own loader, run over the same files. Needs exlib built in
/// Debug.</summary>
public class LayoutRulesTwinTests : IDisposable {
  private readonly string root = Path.Combine(
    Path.GetTempPath(),
    "twin-" + Guid.NewGuid().ToString("N")
  );

  public void Dispose() {
    try {
      Directory.Delete(root, true);
    } catch (IOException) { }
  }

  private const string One =
    """{"at": [0, 0, 0], "collision": [{"box": [0, 0, 0, 16, 8, 16]}]}""";

  private const string Drawn =
    "\"stages\": [{\"name\": \"base\", \"elements\": [\"A\"]}],";

  private static string Layout(string cells, string? extra = null) =>
    $$"""{"schema": 1, {{extra ?? Drawn}} "cells": [{{cells}}]}""";

  private static string Cell(string at, string rest = "") =>
    $$"""{"at": {{at}}, "collision": [{"box": [0, 0, 0, 16, 8, 16]}] {{rest}}}""";

  public static TheoryData<string, string, string, string> Cases =>
    new()
    {
      { "valid", Layout($"{One}, {Cell("[1, 0, 0]")}"), "", "base" },
      {
        "zero-width box",
        Layout(
          """{"at": [0, 0, 0], "collision": [{"box": [5, 0, 0, 5, 8, 16]}]}"""
        ),
        "",
        "base"
      },
      { "cell twice", Layout($"{One}, {Cell("[0, 0, 0]")}"), "", "base" },
      { "unknown root key", Layout(One, Drawn + "\"extra\": 1,"), "", "base" },
      { "not json", "{", "", "base" },
      {
        "schema two",
        Layout(One).Replace("\"schema\": 1", "\"schema\": 2"),
        "",
        "base"
      },
      { "missing schema", "{\"cells\": []}", "", "base" },
      {
        "behaviour cell missing",
        Layout($"{One}, {Cell("[1, 0, 0]")}"),
        "2,0,0",
        "base"
      },
      {
        "behaviour cell present",
        Layout($"{One}, {Cell("[1, 0, 0]")}"),
        "1,0,0",
        "base"
      },
      {
        "control not declared",
        Layout(
          $$"""{{One}}, {{Cell("[1, 0, 0]", ", \"controls\": [{\"id\": \"lid\", \"box\": {\"box\": [0, 0, 0, 1, 1, 1]}}]")}}"""
        ),
        "",
        "base"
      },
      {
        "control twice",
        Layout(
          One,
          Drawn + "\"controls\": [{\"id\": \"a\"}, {\"id\": \"a\"}],"
        ),
        "",
        "base"
      },
      {
        "control element empty",
        Layout(
          One,
          Drawn + "\"controls\": [{\"id\": \"a\", \"elements\": [\"\"]}],"
        ),
        "",
        "base"
      },
      {
        "control elements listed",
        Layout(
          One,
          Drawn
            + "\"controls\": [{\"id\": \"a\", \"elements\": [\"A\", \"-A/B\"]}],"
        ),
        "",
        "base"
      },
      {
        "stage not in the definition",
        Layout(
          One,
          "\"stages\": [{\"name\": \"roof\", \"elements\": [\"Roof\"]}],"
        ),
        "",
        "base"
      },
      {
        "stage with no entry",
        Layout(
          One,
          "\"stages\": [{\"name\": \"base\", \"elements\": [\"A\"]}],"
        ),
        "",
        "base,top"
      },
      {
        "stage twice",
        Layout(
          One,
          "\"stages\": [{\"name\": \"base\", \"elements\": [\"A\"]}, {\"name\": \"base\", \"elements\": [\"B\"]}],"
        ),
        "",
        "base"
      },
      {
        "reach into a cell",
        Layout(
          $$"""{{One}}, {{Cell("[1, 0, 0]", ", \"reach\": [{\"at\": [-1, 0, 0], \"collision\": [{\"box\": [0, 0, 0, 16, 8, 16]}]}]")}}"""
        ),
        "",
        "base"
      },
      {
        "reach at the cell",
        Layout($$"""{"at": [0, 0, 0], "reach": [{"at": [0, 0, 0]}]}"""),
        "",
        "base"
      },
      {
        "emptied with a base stage's box",
        Layout(
          """{"at": [0, 0, 0], "emptied": true, "selection": [{"box": [0, 0, 0, 16, 8, 16], "stage": "base"}]}"""
        ),
        "",
        "base"
      },
      {
        "face letters",
        Layout(Cell("[0, 0, 0]", ", \"attachFaces\": \"nu\"")),
        "",
        "base"
      },
      {
        "unknown face letter",
        Layout(Cell("[0, 0, 0]", ", \"attachFaces\": \"nx\"")),
        "",
        "base"
      },
      {
        "face letter twice",
        Layout(Cell("[0, 0, 0]", ", \"attachFaces\": \"nn\"")),
        "",
        "base"
      },
      {
        "face letters as a number",
        Layout(Cell("[0, 0, 0]", ", \"attachFaces\": 3")),
        "",
        "base"
      },
      {
        "emptied with boxes",
        Layout(
          """{"at": [0, 0, 0], "emptied": true, "collision": [{"box": [0, 0, 0, 16, 8, 16]}]}"""
        ),
        "",
        "base"
      },
    };

  private static (Type Loader, Type Context, Type Failure) ExlibRules() {
    Assembly exlib = Assembly.LoadFrom(
      FixturePath.Tree("lib/src/ExpandedLib/bin/Debug/Mods/mod/exlib.dll")
    );
    Type? loader = exlib.GetType("ExpandedLib.Structures.LayoutLoader");
    Type? context = exlib.GetType("ExpandedLib.Structures.LayoutContext");
    Type? failure = exlib.GetType("ExpandedLib.Structures.LayoutException");
    Assert.NotNull(loader?.GetMethod("Parse"));
    Assert.NotNull(context);
    Assert.NotNull(failure);
    return (loader!, context!, failure!);
  }

  private static (string File, string Field)? Theirs(
    (Type Loader, Type Context, Type Failure) exlib,
    string json,
    string behaviour,
    string[] stages
  ) {
    var cells = behaviour
      .Split(' ', StringSplitOptions.RemoveEmptyEntries)
      .Select(c => c.Split(',').Select(int.Parse).ToArray())
      .Select(c => (c[0], c[1], c[2]))
      .ToHashSet();
    object context = Activator.CreateInstance(
      exlib.Context,
      cells,
      stages.ToList()
    )!;
    try {
      exlib
        .Loader.GetMethod("Parse")!
        .Invoke(null, [json, "layout.json", context]);
      return null;
    } catch (TargetInvocationException e)
        when (exlib.Failure.IsInstanceOfType(e.InnerException)) {
      object x = e.InnerException!;
      return (
        (string)exlib.Failure.GetProperty("File")!.GetValue(x)!,
        (string)exlib.Failure.GetProperty("Field")!.GetValue(x)!
      );
    }
  }

  private (string File, string Field)? Ours(
    string json,
    string behaviour,
    string[] stages
  ) {
    string mod = Path.Combine(root, "mods", "demo");
    string layouts = Path.Combine(mod, "assets", "demo", "layouts");
    Directory.CreateDirectory(layouts);
    File.WriteAllText(Path.Combine(layouts, "case.json"), json);
    string file = Path.Combine(
      mod,
      "assets",
      "demo",
      "blocktypes",
      "case.json"
    );
    var definition = new JObject {
      ["entityBehaviors"] = new JArray(
        new JObject {
          ["name"] = "ExRightClickConstructable",
          ["properties"] = new JObject {
            ["stages"] = new JArray(
              stages.Select(n => new JObject { ["name"] = n })
            ),
          },
        }
      ),
      ["attributes"] = new JObject {
        ["layout"] = "demo:case",
        ["fillerOffsets"] = new JArray(
          behaviour
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.Split(',').Select(int.Parse).ToArray())
            .Select(c => new JObject {
              ["x"] = c[0],
              ["y"] = c[1],
              ["z"] = c[2],
              ["behaviors"] = new JArray(),
            })
        ),
      },
    };
    try {
      DefinitionLayouts.Resolved(definition, file);
      return null;
    } catch (LayoutFileException e) {
      return (e.File, e.Field);
    }
  }

  // Fails when either copy of the rules accepts, rejects or locates a case the other does not.
  [Theory]
  [MemberData(nameof(Cases))]
  public void Both_rule_sets_judge_a_layout_alike(
    string name,
    string json,
    string behaviour,
    string stages
  ) {
    var exlib = ExlibRules();
    string[] names = stages.Split(',');
    var theirs = Theirs(exlib, json, behaviour, names);
    var ours = Ours(json, behaviour, names);
    Assert.Equal(theirs == null, ours == null);
    Assert.Equal(theirs?.Field, ours?.Field);
  }
}
