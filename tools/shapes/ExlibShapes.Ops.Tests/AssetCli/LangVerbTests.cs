using System;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Ops.Assets;
using Xunit;

namespace ExpandedLib.Shapes.Ops.Tests.Assets;

public sealed class LangVerbTests : IDisposable {
  private readonly string _root = Path.Combine(
    Path.GetTempPath(),
    "asset-cli-" + Guid.NewGuid().ToString("N")
  );
  private string _out = "";
  private string _err = "";

  public LangVerbTests() {
    Write("modinfo.json", "{\"modid\": \"demo\"}");
    foreach (string code in new[] { "en", "ru" })
      Write($"assets/demo/lang/{code}.json", "{\n  \"a\": \"A\"\n}\n");
    Directory.CreateDirectory(Path.Combine(_root, "src"));
  }

  public void Dispose() => Directory.Delete(_root, true);

  private void Write(string relative, string text) {
    string path = Path.Combine(_root, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, text);
  }

  private string Lang(string code) =>
    File.ReadAllText(Path.Combine(_root, "assets/demo/lang", code + ".json"));

  private int Run(string[] args, string input = "", string? folder = null) {
    var output = new StringWriter { NewLine = "\n" };
    var error = new StringWriter { NewLine = "\n" };
    int code = AssetCli.Run(
      args,
      output,
      error,
      new StringReader(input),
      folder ?? _root
    );
    _out = output.ToString();
    _err = error.ToString();
    return code;
  }

  // Fails when the changed lines do not give the file, the key and both texts.
  [Fact]
  public void Set_writes_and_prints_each_file() {
    Assert.Equal(
      0,
      Run(
        ["lang", "set", "b", "--en", "B", "--ru", "Б"],
        folder: Path.Combine(_root, "src")
      )
    );

    Assert.Equal(
      "changed  ../assets/demo/lang/en.json  b  none -> \"B\"\n"
        + "changed  ../assets/demo/lang/ru.json  b  none -> \"Б\"\n",
      _out
    );
    Assert.Equal("{\n  \"a\": \"A\",\n  \"b\": \"Б\"\n}\n", Lang("ru"));
  }

  // Fails when --dry-run writes, or prints other than a run does.
  [Fact]
  public void A_dry_run_prints_and_writes_nothing() {
    Assert.Equal(0, Run(["lang", "set", "a", "--en", "Z", "--dry-run"]));

    Assert.Equal(
      "changed  assets/demo/lang/en.json  a  \"A\" -> \"Z\"\n"
        + "out of date  ru  a\n",
      _out
    );
    Assert.Equal("{\n  \"a\": \"A\"\n}\n", Lang("en"));
  }

  // Fails when --from - is not read from the input, or an unchanged run writes lines of change.
  [Fact]
  public void From_reads_many_keys_from_the_input() {
    string json = "{\"b\": {\"en\": \"B\", \"ru\": \"B\"}}";

    Assert.Equal(0, Run(["lang", "set", "--from", "-"], json));
    Assert.Contains("\"b\": \"B\"", Lang("en"));
    Assert.Equal(0, Run(["lang", "set", "--from", "-"], json));
    Assert.Equal("nothing to change\n", _out);
  }

  // Fails when a refusal exits 0, writes, or does not start its line with the file.
  [Fact]
  public void A_refusal_exits_1_and_a_missing_key_2() {
    Assert.Equal(1, Run(["lang", "set", "b", "--en", "B"]));
    Assert.StartsWith("assets/demo/lang/ru.json: b: ", _err);
    Assert.DoesNotContain("b", Lang("en"));
    Assert.Equal(2, Run(["lang", "remove", "gone"]));
  }

  // Fails when bad usage does not exit 2.
  [Theory]
  [InlineData("lang")]
  [InlineData("lang set")]
  [InlineData("lang set b")]
  [InlineData("lang set b --de B")]
  [InlineData("lang rename a")]
  [InlineData("lang remove a --domain other")]
  [InlineData("lang remove a --mod nowhere")]
  [InlineData("shape")]
  public void Bad_usage_exits_2(string line) =>
    Assert.Equal(2, Run(line.Split(' ')));

  // Fails when a mod with lang files in two domains is edited without the domain said.
  [Fact]
  public void Several_domains_need_the_domain_said() {
    Write("assets/game/lang/en.json", "{}");

    Assert.Equal(2, Run(["lang", "set", "a", "--en", "Z"]));
    Assert.Contains("demo, game", _err);
    Assert.Equal(0, Run(["lang", "set", "a", "--en", "Z", "--domain", "demo"]));
  }

  // Fails when the dependents are not cut at 40 lines, or --all does not print them.
  [Fact]
  public void Dependents_are_cut_at_40_lines() {
    Write("src/A.cs", string.Concat(Enumerable.Repeat("var k = \"a\";\n", 45)));

    Assert.Equal(0, Run(["lang", "set", "a", "--en", "Z", "--dry-run"]));
    Assert.Equal(40, _out.Split('\n').Count(l => l.StartsWith("see  ")));
    Assert.Contains("5 more lines left out (--all)", _out);

    Run(["lang", "set", "a", "--en", "Z", "--all", "--dry-run"]);
    Assert.Equal(45, _out.Split('\n').Count(l => l.StartsWith("see  ")));
  }

  // Fails when a malformed --from is taken, or is refused for another reason than its own.
  [Theory]
  [InlineData("[]", "stdin: not {")]
  [InlineData("{\"b\": {}}", "stdin: not {")]
  [InlineData("{\"b\": {\"en\": 1, \"ru\": \"B\"}}", "stdin: not {")]
  [InlineData("{\"b\": {\"de\": \"B\"}}", "stdin: b: no language de")]
  [InlineData(
    "{\"b\": {\"en\": \"1\", \"en\": \"2\", \"ru\": \"B\"}}",
    "stdin: b: en given twice"
  )]
  public void A_malformed_from_exits_2(string json, string reason) {
    Assert.Equal(2, Run(["lang", "set", "--from", "-"], json));
    Assert.StartsWith(reason, _err);
    Assert.DoesNotContain("\"b\"", Lang("en"));
  }

  // Fails when --from and a text option are taken together.
  [Fact]
  public void From_takes_no_text_options() {
    Assert.Equal(2, Run(["lang", "set", "--from", "-", "--en", "B"], "{}"));
    Assert.Equal("--from takes no text options\n", _err);
  }

  // Fails when a mod without lang files is not told so.
  [Fact]
  public void A_mod_without_lang_files_is_named() {
    Directory.Delete(Path.Combine(_root, "assets/demo/lang"), true);

    Assert.Equal(2, Run(["lang", "set", "a", "--en", "Z"]));
    Assert.EndsWith(": no lang files\n", _err);
  }

  // Fails when a lang file that is not JSON ends the run other than with exit 1 and its path.
  [Fact]
  public void A_lang_file_that_is_not_json_exits_1() {
    Write("assets/demo/lang/ru.json", "{ nope");

    Assert.Equal(1, Run(["lang", "set", "a", "--en", "Z"]));
    Assert.Contains("ru.json", _err);
    Assert.Equal("{\n  \"a\": \"A\"\n}\n", Lang("en"));
  }
}
