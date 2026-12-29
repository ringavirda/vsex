using System.IO;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests;

/// <summary><c>gen</c> on a mod of its own, outside any repository and any tree of ours.</summary>
public class CliOutsideTests {
  private static void Mod(Workspace w) {
    Directory.CreateDirectory(Path.Combine(w.Dir, "assets"));
    File.WriteAllText(
      Path.Combine(w.Dir, "modinfo.json"),
      """{ "modid": "roze" }"""
    );
  }

  [Fact]
  public void Cli_gen_takes_the_domain_from_the_mod_the_spec_lies_in() {
    using var w = new Workspace(ours: false);
    Mod(w);
    File.WriteAllText(
      w.SettingsFile,
      File.ReadAllText(w.SettingsFile).Replace("iiex", "roze")
    );
    string runtime = Path.Combine(w.Dir, "runtime");

    (int exit, _, string err) = w.Gen(
      w.MachineSpec(Workspace.Casting()),
      "--runtime",
      runtime
    );

    Assert.True(exit == 0, err);
    string text = File.ReadAllText(
      Path.Combine(runtime, "cast-planer-bed.json")
    );
    Assert.Contains("roze:block/metal/castiron", text);
    Assert.DoesNotContain("iiex:", text);
  }

  [Fact]
  public void Cli_gen_with_no_mod_and_no_domain_writes_nothing() {
    using var w = new Workspace(ours: false);

    (int exit, _, string err) = w.Gen(
      w.MachineSpec(Workspace.Casting()),
      "--runtime",
      Path.Combine(w.Dir, "runtime")
    );

    Assert.Equal(2, exit);
    Assert.Contains("--domain", err);
    Assert.False(Directory.Exists(w.Out));
  }

  [Fact]
  public void Cli_gen_outside_our_tree_keeps_no_log_and_rewrites_and_checks_its_own_outputs() {
    using var w = new Workspace(ours: false);
    string spec = w.MachineSpec(Workspace.Casting(), Workspace.User());
    foreach (
      string file in new[]
      {
        spec,
        Path.Combine(w.Spec, "blanks", "castbed.json"),
      }
    )
      File.WriteAllText(
        file,
        File.ReadAllText(file).Replace(", \"sha\": \"HEAD\"", "")
      );

    (int exit, _, string err) = w.Gen(spec);
    string first = w.Tree();
    (int again, _, string againErr) = w.Gen(spec);
    string second = w.Tree();
    (int check, string checkOut, string checkErr) = w.Run(
      "check",
      Path.Combine(w.Out, "items"),
      "--settings",
      w.SettingsFile
    );

    Assert.True(exit == 0, err);
    Assert.True(again == 0, againErr);
    Assert.Equal(first, second);
    Assert.DoesNotContain("provenance.jsonl", first);
    Assert.True(check == 0, checkOut + checkErr);
  }

  [Fact]
  public void Cli_gen_outside_our_tree_leaves_an_output_edited_by_hand() {
    using var w = new Workspace(ours: false);
    string spec = w.MachineSpec(Workspace.Casting());
    w.Gen(spec);
    string shape = Path.Combine(
      w.Out,
      "items",
      "cast-planer-bed-proposed.json"
    );
    File.AppendAllText(shape, " ");
    string edited = File.ReadAllText(shape);

    (int exit, _, string err) = w.Gen(spec);

    Assert.Equal(1, exit);
    Assert.Contains("not generated", err);
    Assert.Equal(edited, File.ReadAllText(shape));
  }

  [Fact]
  public void Cli_gen_outside_our_tree_asks_without_keeping_a_question_file() {
    using var w = new Workspace(ours: false);
    w.Write("m.json", Workspace.DrawingWithMystery, Workspace.MysteryRecord);

    (int exit, string output, string err) = w.Gen(
      w.MachineSpec(Workspace.Casting())
    );

    Assert.True(exit == 3, err);
    Assert.Contains("Question:", output);
    Assert.False(File.Exists(Path.Combine(w.Out, "questions.json")));
  }

  [Fact]
  public void Cli_gen_in_a_modders_tree_with_an_exmod_json_keeps_no_log() {
    using var w = new Workspace(ours: false);
    File.WriteAllText(
      Path.Combine(w.Dir, "exmod.json"),
      """{ "mods": { "roze": { "path": "." } } }"""
    );
    w.Write("m.json", Workspace.DrawingWithMystery, Workspace.MysteryRecord);

    (int exit, _, string err) = w.Gen(w.MachineSpec(Workspace.Casting()));

    Assert.True(exit == 3, err);
    Assert.False(File.Exists(Path.Combine(w.Out, "provenance.jsonl")));
    Assert.False(File.Exists(Path.Combine(w.Out, "questions.json")));
  }

  [Fact]
  public void Cli_answer_with_no_stored_question_names_the_spec_option() {
    using var w = new Workspace(ours: false);
    w.Write("m.json", Workspace.DrawingWithMystery, Workspace.MysteryRecord);
    w.Gen(w.MachineSpec(Workspace.Casting()));

    (int exit, _, string err) = w.Run(
      "answer",
      "m.json",
      "Mystery",
      "cast",
      "--root",
      w.Out,
      "--shapes",
      w.Shapes
    );

    Assert.Equal(1, exit);
    Assert.Contains("pass --spec SPEC", err);
  }

  [Fact]
  public void Cli_answer_refuses_a_feature_the_spec_does_not_ask_about() {
    using var w = new Workspace(ours: false);
    w.Write("m.json", Workspace.DrawingWithMystery, Workspace.MysteryRecord);
    string spec = w.MachineSpec(Workspace.Casting());

    (int exit, _, string err) = w.Run(
      "answer",
      "m.json",
      "Base",
      "cast",
      "--spec",
      spec,
      "--root",
      w.Out,
      "--shapes",
      w.Shapes
    );

    Assert.Equal(1, exit);
    Assert.Contains("asks no question \"Base\"", err);
  }

  [Fact]
  public void Cli_gen_outside_our_tree_leaves_a_shape_with_no_record() {
    using var w = new Workspace(ours: false);
    string spec = w.MachineSpec(Workspace.Casting());
    w.Gen(spec);
    string items = Path.Combine(w.Out, "items");
    File.Delete(Path.Combine(items, "cast-planer-bed-proposed.part.json"));
    string tree = w.Tree();

    (int exit, _, string err) = w.Gen(spec);

    Assert.Equal(1, exit);
    Assert.Contains("not generated", err);
    Assert.Equal(tree, w.Tree());
  }

  [Fact]
  public void Cli_gen_outside_our_tree_leaves_a_shape_whose_record_is_not_from_gen() {
    using var w = new Workspace(ours: false);
    string spec = w.MachineSpec(Workspace.Casting());
    w.Gen(spec);
    string record = Path.Combine(
      w.Out,
      "items",
      "cast-planer-bed-proposed.part.json"
    );
    var json = JObject.Parse(File.ReadAllText(record));
    Assert.True(json.Remove("gen"));
    File.WriteAllText(record, json.ToString());
    string tree = w.Tree();

    (int exit, _, string err) = w.Gen(spec);

    Assert.Equal(1, exit);
    Assert.Contains("not generated", err);
    Assert.Equal(tree, w.Tree());
  }

  [Fact]
  public void Cli_gen_names_a_drawing_that_is_not_there() {
    using var w = new Workspace(ours: false);
    string spec = w.MachineSpec(Workspace.Casting());
    File.Delete(Path.Combine(w.Shapes, "m.json"));

    (int exit, _, string err) = w.Gen(spec);

    Assert.Equal(1, exit);
    Assert.Contains("no file at", err);
  }
}
