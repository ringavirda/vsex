using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Assets;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Assets;

public sealed class AssetVerbTests : IDisposable {
  private const string Machine = "assets/demo/config/jobmachines/vice.json";
  private const string Shape = "assets/demo/shapes/lathe.json";

  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-cli-" + Guid.NewGuid().ToString("N")
  );
  private string _out = "";
  private string _err = "";

  public AssetVerbTests() {
    Write("modinfo.json", "{\"modid\": \"demo\"}");
    Write("assets/demo/lang/en.json", "{}");
    Write("assets/demo/config/jobs/flat.json", "{ \"id\": \"flat\" }");
    Write(Machine, "{ \"jobs\": [\"flat\", \"gone\"], \"hits\": 2 }");
    Write(
      Shape,
      "{ \"elements\": [{ \"name\": \"Base\", \"children\": [{ \"name\": \"Foot\" }, "
        + "{ \"name\": \"Lid\" }] }, { \"name\": \"Wing\", \"children\": [{ \"name\": \"Foot\" }] }] }"
    );
    Write(
      "assets/demo/blocktypes/lathe.json",
      "{ \"code\": \"lathe\", \"shape\": { \"base\": \"demo:lathe\", "
        + "\"selectiveElements\": [\"Base/Foot\"] } }"
    );
    Write("src/Lathe.cs", "class L { string Part = \"Lid\"; }\n");
    Write("schemas/jobs.1.json", "{}");
  }

  public void Dispose() => Directory.Delete(_root, true);

  private void Write(string relative, string text) {
    string path = Path.Combine(_root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
  }

  private string Read(string relative) =>
    File.ReadAllText(Path.Combine(_root, relative));

  private int Run(params string[] args) {
    var output = new StringWriter { NewLine = "\n" };
    var error = new StringWriter { NewLine = "\n" };
    int code = AssetCli.Run(args, output, error, null, _root);
    _out = output.ToString();
    _err = error.ToString();
    return code;
  }

  private int Set(params string[] args) =>
    Run(["set", .. args, "--schemas", "schemas"]);

  // Mutation: every finding of the new text refuses, the old ones too.
  [Fact]
  public void Set_passes_an_old_fault_and_prints_it() {
    Assert.Equal(0, Set(Machine, "/hits", "3"));
    Assert.Contains("\"hits\": 3", Read(Machine));
    Assert.Contains($"changed  {Machine}  /hits  2 -> 3", _out);
    Assert.Contains("old finding  " + Machine, _out);
  }

  // Mutation: the check of the new text is out.
  [Fact]
  public void Set_refuses_a_broken_job_reference() {
    string before = Read(Machine);
    Assert.Equal(1, Set(Machine, "/jobs/0", "\"lost\""));
    Assert.Contains("no job lost", _err);
    Assert.DoesNotContain("no job gone", _err);
    Assert.Equal(before, Read(Machine));
  }

  // Mutation: the other files are not checked against the new text.
  [Fact]
  public void Set_refuses_a_name_another_file_still_uses() {
    Assert.Equal(1, Set(Shape, "/elements/0/children/0/name", "\"Leg\""));
    Assert.Contains("no element demo:lathe#Base/Foot", _err);
  }

  // Mutation: --code-seen is not asked for.
  [Fact]
  public void Set_refuses_a_name_that_code_spells_until_it_is_seen() {
    string[] rename = [Shape, "/elements/0/children/1/name", "\"Cap\""];
    Assert.Equal(1, Set(rename));
    Assert.Contains("src/Lathe.cs:1: C# names Lid", _err);
    Assert.Contains("\"Lid\"", Read(Shape));
    Assert.Equal(0, Set([.. rename, "--code-seen"]));
    Assert.Contains("see  src/Lathe.cs:1", _out);
    Assert.Contains("\"Cap\"", Read(Shape));
  }

  // Mutation: a compact definition gives no names.
  [Theory]
  [InlineData("block")]
  [InlineData("item")]
  public void Set_refuses_a_definition_code_that_code_spells(string kind) {
    const string def = "defs/gear.json";
    Write(
      def,
      $"{{ \"schema\": 1, \"kind\": \"{kind}\", \"code\": \"gear\" }}"
    );
    Write("src/Gear.cs", "class G { string Code = \"demo:gear\"; }\n");
    Write("schemas/def.1.json", "{}");

    Assert.Equal(1, Set(def, "/code", "\"cog\""));
    Assert.Contains("src/Gear.cs:1: C# names demo:gear", _err);
    Assert.Contains("\"gear\"", Read(def));
  }

  // Mutation: --dry-run writes.
  [Fact]
  public void Set_dry_run_insert_remove_and_nothing() {
    string before = Read(Machine);
    Assert.Equal(
      0,
      Set(Machine, "/jobs/-", "--insert", "\"flat\"", "--dry-run")
    );
    Assert.Contains("none -> \"flat\"", _out);
    Assert.Equal(before, Read(Machine));
    Assert.Equal(0, Set(Machine, "/jobs/1", "--remove"));
    Assert.Contains("\"gone\" -> none", _out);
    Assert.DoesNotContain("gone", Read(Machine));
    Assert.Equal(0, Set(Machine, "/hits", "2"));
    Assert.Equal("nothing to change\n", _out);
  }

  // Mutation: a made file or a lang file is written.
  [Fact]
  public void Set_refuses_lang_and_made_files() {
    Assert.Equal(1, Set("assets/demo/lang/en.json", "/a", "--insert", "\"A\""));
    Assert.Contains("asset lang", _err);
    Write("castings/runtime-provenance.jsonl", "{\"path\": \"lathe.json\"}\n");
    Assert.Equal(1, Set(Shape, "/elements/1/name", "\"Fin\""));
    Assert.Contains("casting generator", _err);
    Assert.Contains("\"Wing\"", Read(Shape));
  }

  // Mutation: a usage fault leaves as 1.
  [Theory]
  [InlineData("/nope", "1")]
  [InlineData("/hits", "bare")]
  [InlineData("hits", "1")]
  public void Set_usage_faults_leave_as_two(string pointer, string value) {
    Assert.Equal(2, Set(Machine, pointer, value));
  }

  [Fact]
  public void Set_lists_what_the_build_rewrites_from_a_def() {
    Write("defs/ingot.json", "{ \"kind\": \"item\", \"size\": 1 }");
    Write("assets/demo/itemtypes/ingot.json", "{ \"code\": \"ingot\" }");
    Write("schemas/def.1.json", "{}");
    Assert.Equal(0, Set("defs/ingot.json", "/size", "2"));
    Assert.Contains("built  assets/demo/itemtypes/ingot.json", _out);
  }

  [Fact]
  public void Set_outside_a_mod_says_so() {
    string alone = Path.Combine(_root + "-alone", "a.json");
    Directory.CreateDirectory(Path.GetDirectoryName(alone)!);
    File.WriteAllText(alone, "{ \"a\": 1 }");
    try {
      var output = new StringWriter { NewLine = "\n" };
      Assert.Equal(
        0,
        AssetCli.Run(
          ["set", alone, "/a", "2"],
          output,
          output,
          null,
          Path.GetDirectoryName(alone)
        )
      );
      Assert.Contains(
        "not in a mod: dependents not looked for",
        output.ToString()
      );
    } finally {
      Directory.Delete(Path.GetDirectoryName(alone)!, true);
    }
  }

  // Mutation: list reads the shapes.
  [Fact]
  public void List_passes_a_broken_shape_that_check_reports() {
    Write("assets/demo/shapes/broken.json", "{ \"elements\": ");
    Assert.Equal(0, Run("list", "shape"));
    Assert.Contains("assets/demo/shapes/broken.json  shape", _out);
    Assert.Equal("", _err);
    Assert.DoesNotContain("jobs", _out);
    Assert.Equal(1, Run("check", "--schemas", "schemas"));
    Assert.Contains("assets/demo/shapes/broken.json", _err);
  }

  [Fact]
  public void Check_of_one_file_reports_it_alone() {
    Assert.Equal(
      0,
      Run("check", "assets/demo/config/jobs/flat.json", "--schemas", "schemas")
    );
    Assert.StartsWith("0 files without a schema", _out);
    Assert.Equal(1, Run("check", Machine, "--schemas", "schemas"));
    Assert.Contains("/jobs/1  no job gone", _err);
    Assert.StartsWith("1 files without a schema", _out);
  }

  // Mutation: list takes no notice of --match or of who made a file.
  [Fact]
  public void List_filters_and_marks_made_files() {
    Write("castings/runtime-provenance.jsonl", "{\"path\": \"lathe.json\"}\n");
    Assert.Equal(0, Run("list", "--match", "shapes/"));
    Assert.StartsWith(Shape + "  shape  made by the casting generator", _out);
    Assert.Single(_out.TrimEnd('\n').Split('\n'));
  }

  [Fact]
  public void Read_prints_a_value_an_element_and_a_summary_of_a_shape() {
    Assert.Equal(0, Run("read", Machine, "/jobs/1"));
    Assert.Equal(Machine + ":1\n\"gone\"\n", _out);
    Assert.Equal(0, Run("read", "shape:demo:lathe"));
    Assert.Equal(Shape + ":1\nkeys: elements\nelements: 5\n", _out);
    Assert.Equal(0, Run("read", Shape, "Base/Foot"));
    Assert.Equal(Shape + ":1\n{ \"name\": \"Foot\" }\n", _out);
    Assert.Equal(2, Run("read", Shape, "Foot"));
    Assert.Contains("names Base/Foot, Wing/Foot", _err);
  }

  // Mutation: two siblings of one name are listed as two paths.
  [Fact]
  public void Two_siblings_of_one_name_are_sent_to_set() {
    Write(
      "assets/demo/shapes/twin.json",
      "{ \"elements\": [{ \"name\": \"a\" }, { \"name\": \"a\" }] }"
    );
    Assert.Equal(2, Run("read", "shape:demo:twin", "a"));
    Assert.Contains(
      "asset set with the pointer /elements/0, /elements/1",
      _err
    );
  }

  // Mutation: an element is searched for by its leaf name in JSON references.
  [Fact]
  public void Refs_names_what_uses_an_element_a_file_and_a_name() {
    Assert.Equal(0, Run("refs", "demo:lathe#Base/Foot"));
    Assert.StartsWith("names  assets/demo/blocktypes/lathe.json:1", _out);
    Assert.Equal(0, Run("refs", "demo:lathe#Wing/Foot"));
    Assert.Equal("nothing names demo:lathe#Wing/Foot\n", _out);
    Assert.Equal(0, Run("refs", "assets/demo/config/jobs/flat.json"));
    Assert.Contains("names  " + Machine + ":1", _out);
    Assert.DoesNotContain("flat.json", _out);
    Assert.Equal(0, Run("refs", "flat"));
    Assert.Contains(Machine, _out);
  }

  // Mutation: CompactDefinition dropped from ToFile.
  [Fact]
  public void Refs_names_what_uses_the_code_of_a_def() {
    Write("defs/ore/gear.json", "{ \"kind\": \"item\", \"code\": \"gear\" }");
    Write(
      "assets/demo/recipes/grid/gear.json",
      "{ \"output\": { \"type\": \"item\", \"code\": \"demo:gear\" } }"
    );
    Write("src/Gear.cs", "class G { string Code = \"demo:gear\"; }\n");
    Assert.Equal(0, Run("refs", "def:demo:ore/gear"));
    Assert.Contains("assets/demo/recipes/grid/gear.json:1", _out);
    Assert.Contains("src/Gear.cs:1", _out);
    Assert.DoesNotContain("defs/ore/gear.json", _out);
  }

  // Mutation: the list is not cut at 40.
  [Fact]
  public void Refs_cuts_a_long_list_unless_all() {
    Write(
      "src/Many.cs",
      "class M {\n"
        + string.Concat(
          Enumerable.Range(0, 45).Select(i => $"string F{i} = \"flat\";\n")
        )
        + "}\n"
    );
    Assert.Equal(0, Run("refs", "flat"));
    Assert.Contains("more lines left out (--all)", _out);
    Assert.Equal(41, _out.TrimEnd('\n').Split('\n').Length);
    Assert.Equal(0, Run("refs", "flat", "--all"));
    Assert.DoesNotContain("left out", _out);
  }
}
