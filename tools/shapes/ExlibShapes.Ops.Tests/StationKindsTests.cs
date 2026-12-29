using System;
using System.IO;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Generators;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests;

/// <summary>Stations read from casting machines.</summary>
public class StationKindsTests {
  private static string Iiex() {
    var at = new DirectoryInfo(AppContext.BaseDirectory);
    while (!Directory.Exists(Path.Combine(at.FullName, "mods", "iiex")))
      at = at.Parent!;
    return Path.Combine(at.FullName, "mods", "iiex");
  }

  private static void Machine(
    string mod,
    string file,
    string code,
    string work = "casting",
    string moulds = "\"open\"",
    string sand = "base"
  ) {
    string path = Path.Combine(
      mod,
      "assets",
      "other",
      "config",
      "jobmachines",
      file + ".json"
    );
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(
      path,
      $$"""
      { "schema": 1, "machine": "other:{{code}}", "work": "{{work}}", "data": { "moulds": [ {{moulds}} ],
        "sand": { "base": "other:box/{{sand}}", "half": "other:box/half" } } }
      """
    );
  }

  // A mod whose one casting station has the floor flask's sand, its boxes nested under a box with no volume; its
  // file lies a folder down, after a machine of other work with the same code.
  private static string OtherMod(Workspace w, string moulds = "\"open\"") {
    string mod = Path.Combine(w.Dir, "other");
    string shapes = Path.Combine(mod, "assets", "other", "shapes", "box");
    Directory.CreateDirectory(shapes);
    Machine(mod, "anvil", "rozebox", work: "anvil", sand: "none");
    Machine(mod, "flask/other", "rozebox", moulds: moulds);
    foreach ((string name, int top) in new[] { ("base", 14), ("half", 8) })
      File.WriteAllText(
        Path.Combine(shapes, name + ".json"),
        $$"""
        { "elements": [ { "name": "Pad", "from": [0, -16, 0], "to": [0, -16, 0], "children": [
          { "name": "West", "from": [2, 18, -14], "to": [16, {{top
          + 16}}, 14] },
          { "name": "East", "from": [16, 18, -14], "to": [30, {{top
          + 16}}, 14] } ] } ] }
        """
      );
    return mod;
  }

  private static Settings Settings(Workspace w) =>
    ExpandedLib.Shapes.Core.Settings.ReadFile(w.SettingsFile);

  private static string Spec(Workspace w, params string[] stations) {
    string path = Path.Combine(w.Spec, "stations.json");
    File.WriteAllText(
      path,
      $$"""{ "castings": [ {{string.Join(
        ", ",
        Array.ConvertAll(stations, s => $$"""{ "station": "{{s}}" }""")
      )}} ] }"""
    );
    return path;
  }

  [Fact]
  public void Cli_gen_pours_at_the_station_of_another_mod() {
    using var w = new Workspace(ours: false);
    string mod = OtherMod(w);
    string spec = w.MachineSpec(
      Workspace.Casting().Replace("\"floor\"", "\"rozebox\"")
    );

    (int exit, string output, string err) = w.Gen(spec, "--with", mod);

    Assert.True(exit == 0, err);
    Assert.Contains("rozebox-filling-cast-planer-bed [", output);
  }

  [Fact]
  public void Cli_check_skips_the_pouring_gates_at_a_station_gen_took_from_a_machine() {
    using var w = new Workspace(ours: false);
    string mod = OtherMod(w);
    w.Gen(
      w.MachineSpec(Workspace.Casting().Replace("\"floor\"", "\"rozebox\"")),
      "--with",
      mod
    );

    (int exit, string output, string err) = w.Run(
      "check",
      Path.Combine(w.Out, "items"),
      "--settings",
      w.SettingsFile
    );

    Assert.True(exit == 0, output + err);
    Assert.Contains(
      "SKIP impression: station 'rozebox' has no inlet and no drop",
      output
    );
    Assert.Matches(@"PASS \S+ \S+pattern-cast-planer-bed-proposed", output);
    Assert.Matches(
      @"gates: \d+ pass, 0 fail, 0 question, [1-9]\d* skip",
      output
    );
  }

  [Fact]
  public void Cli_show_counts_the_gates_a_bare_station_skips() {
    using var w = new Workspace(ours: false);
    string mod = OtherMod(w);
    w.Gen(
      w.MachineSpec(Workspace.Casting().Replace("\"floor\"", "\"rozebox\"")),
      "--with",
      mod
    );

    (int exit, string output, string err) = w.Run(
      "show",
      Path.Combine(
        w.Out,
        "items",
        "rozebox-filling-cast-planer-bed-proposed.json"
      ),
      "--settings",
      w.SettingsFile
    );

    Assert.True(exit == 0, err);
    Assert.Matches(
      @"gates: \d+ pass, 0 fail, 0 question, [1-9]\d* skip",
      output
    );
    Assert.Contains("  skip impression", output);
  }

  [Fact]
  public void The_station_of_the_exact_code_is_taken_over_the_flask_one() {
    using var w = new Workspace(ours: false);
    string mod = OtherMod(w);
    Machine(mod, "a", "rozeflask");
    Machine(mod, "b", "roze", moulds: "\"open\", \"closed\"");

    Station s = StationKinds.Add(Settings(w), Spec(w, "roze"), mod).Stations[
      "roze"
    ];

    Assert.Equal("roze", s.Flask);
    Assert.Equal(8, s.Parting);
  }

  [Fact]
  public void Cli_answer_asks_the_spec_again_outside_our_tree() {
    using var w = new Workspace(ours: false);
    string mod = OtherMod(w);
    w.Write("m.json", Workspace.DrawingWithMystery, Workspace.MysteryRecord);
    w.Write("c.json", Workspace.Drawing, Workspace.Record);
    // The second casting has no question, so the spec needs its station to run.
    string whole = Workspace
      .Casting(item: "cast-planer-table")
      .Replace("\"source\": {", "\"source\": { \"shape\": \"c.json\",");
    string spec = w.MachineSpec(
      (Workspace.Casting() + ", " + whole).Replace("\"floor\"", "\"rozebox\"")
    );
    (int asked, _, _) = w.Gen(spec, "--with", mod);

    (int exit, _, string err) = w.Run(
      "answer",
      "m.json",
      "Mystery",
      "cast",
      "--spec",
      spec,
      "--with",
      mod,
      "--root",
      w.Out,
      "--shapes",
      w.Shapes
    );
    (int after, _, string afterErr) = w.Gen(spec, "--with", mod);

    Assert.Equal(3, asked);
    Assert.True(exit == 0, err);
    Assert.True(after == 0, afterErr);
    Assert.False(File.Exists(Path.Combine(w.Out, "questions.json")));
  }

  [Fact]
  public void The_sand_of_a_casting_machine_is_the_bounds_of_its_base_shape() {
    using var w = new Workspace(ours: false);

    Station s = StationKinds
      .Add(Settings(w), Spec(w, "rozebox"), OtherMod(w))
      .Stations["rozebox"];

    Assert.Equal([2, 2, -14], s.SandFrom);
    Assert.Equal([30, 14, 14], s.SandTo);
    Assert.Equal(2, s.Floor);
    Assert.Null(s.Parting);
    Assert.Equal("rozebox", s.Flask);
  }

  [Fact]
  public void A_casting_machine_taking_a_closed_mould_is_parted_at_its_half_sand() {
    using var w = new Workspace(ours: false);

    Station s = StationKinds
      .Add(Settings(w), Spec(w, "rozebox"), OtherMod(w, "\"open\", \"closed\""))
      .Stations["rozebox"];

    Assert.Equal(8, s.Parting);
  }

  [Fact]
  public void The_casting_machines_of_iiex_give_the_stations_its_settings_declare() {
    using var w = new Workspace(ours: false);
    Settings none = Settings(w);
    var empty = new Settings {
      Textures = none.Textures,
      Roles = none.Roles,
      Stations = new System.Collections.Generic.Dictionary<string, Station>(),
      LintProfile = none.LintProfile,
      Steps = none.Steps,
    };
    Settings ours = ExpandedLib.Shapes.Core.Settings.ReadFile(
      Path.Combine(Iiex(), "shapetool.json")
    );

    Settings read = StationKinds.Add(
      empty,
      Spec(w, "small", "floor", "pit", "long"),
      Iiex()
    );

    foreach (string name in new[] { "small", "floor", "pit", "long" }) {
      Station declared = ours.Stations[name];
      Station derived = read.Stations[name];
      Assert.Equal(declared.SandFrom, derived.SandFrom);
      Assert.Equal(declared.SandTo, derived.SandTo);
      Assert.Equal(declared.Floor, derived.Floor);
      Assert.Equal(declared.Parting, derived.Parting);
      Assert.Equal(declared.HeadHeight, derived.HeadHeight);
      Assert.Equal(name + "flask", derived.Flask);
    }
    foreach (string name in new[] { "floor", "pit", "long" })
      Assert.Equal(ours.Stations[name].Tap, read.Stations[name].Tap);
    Assert.Equal(ours.Stations["long"].Tap2, read.Stations["long"].Tap2);
  }

  [Fact]
  public void A_declared_station_is_not_read_from_a_machine() {
    using var w = new Workspace(ours: false);
    Settings declared = Settings(w);

    Settings read = StationKinds.Add(declared, Spec(w, "floor"), Iiex());

    Assert.Same(declared.Stations["floor"], read.Stations["floor"]);
  }

  [Fact]
  public void A_casting_machine_with_a_sand_shape_that_is_not_there_is_refused() {
    using var w = new Workspace(ours: false);
    string mod = OtherMod(w);
    File.Delete(
      Path.Combine(mod, "assets", "other", "shapes", "box", "base.json")
    );

    CastGenException e = Assert.Throws<CastGenException>(() =>
      StationKinds.Add(Settings(w), Spec(w, "rozebox"), mod)
    );

    Assert.Contains("other:box/base", e.Message);
  }

  [Fact]
  public void Cli_gen_refuses_a_with_folder_that_is_no_mod() {
    using var w = new Workspace(ours: false);

    (int exit, _, string err) = w.Gen(
      w.MachineSpec(Workspace.Casting()),
      "--with",
      w.Shapes
    );

    Assert.Equal(2, exit);
    Assert.Contains("no assets folder", err);
  }
}
