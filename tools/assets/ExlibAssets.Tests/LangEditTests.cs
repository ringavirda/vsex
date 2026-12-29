using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public sealed class LangEditTests : IDisposable {
  private readonly TempMod _mod = new();
  private readonly EditSet _edits = new();

  public LangEditTests() {
    foreach (string code in new[] { "en", "ru", "uk" })
      _mod.Add(
        $"assets/demo/lang/{code}.json",
        "{\n  \"block-a-one\": \"One\",\n  \"item-x\": \"X {0}\",\n"
          + "  \"block-a-two\": \"Two\",\n  \"demo:held-b\": \"B\"\n}\n"
      );
    _mod.Add("assets/demo/lang/worldconfig-en.json", "{}");
  }

  public void Dispose() => _mod.Dispose();

  private LangEdit Lang => new(_edits, _mod.Root, "demo");

  private string Pending(string code) =>
    _edits
      .Document(
        Path.Combine(_mod.Root, "assets", "demo", "lang", code + ".json")
      )
      .Text;

  private static (string, IReadOnlyDictionary<string, string>) Item(
    string key,
    string? en = null,
    string? ru = null,
    string? uk = null
  ) =>
    (
      key,
      new[] { ("en", en), ("ru", ru), ("uk", uk) }
        .Where(p => p.Item2 != null)
        .ToDictionary(p => p.Item1, p => p.Item2!)
    );

  private static (string, IReadOnlyDictionary<string, string>) All(
    string key,
    string text
  ) => Item(key, text, text, text);

  // Fails when a worldconfig file counts as a language: a new key then lacks its text.
  [Fact]
  public void The_languages_are_the_lang_files_but_the_world_configs() =>
    Assert.Equal(["en", "ru", "uk"], Lang.Codes);

  // Fails when a new key goes to the end rather than after its kin, or keys of one call part.
  [Fact]
  public void New_keys_go_together_after_the_last_key_of_their_prefix() {
    var result = Lang.Set([All("block-a-three", "3"), All("item-y", "Y")]);

    Assert.Empty(result.Refusals);
    Assert.Equal(
      "{\n  \"block-a-one\": \"One\",\n  \"item-x\": \"X {0}\",\n"
        + "  \"block-a-two\": \"Two\",\n  \"block-a-three\": \"3\",\n"
        + "  \"item-y\": \"Y\",\n  \"demo:held-b\": \"B\"\n}\n",
      Pending("uk")
    );
  }

  // Fails when --after is not honoured, or a key without kin does not go last.
  [Fact]
  public void A_new_key_goes_after_the_named_one_else_last() {
    Lang.Set([All("note-n", "N")], "block-a-one");
    Lang.Set([All("zzz", "Z")]);

    Assert.Equal(
      "{\n  \"block-a-one\": \"One\",\n  \"note-n\": \"N\",\n"
        + "  \"item-x\": \"X {0}\",\n  \"block-a-two\": \"Two\",\n"
        + "  \"demo:held-b\": \"B\",\n  \"zzz\": \"Z\"\n}\n",
      Pending("en")
    );
    Assert.True(Lang.Set([All("q", "Q")], "gone").Refusals.Single().Address);
  }

  // Fails when a present key needs every language, or the languages left alone are not named.
  [Fact]
  public void A_present_key_changes_the_given_language_and_names_the_others() {
    var result = Lang.Set([Item("block-a-one", en: "Uno")]);

    Assert.Equal(
      [("ru", "block-a-one"), ("uk", "block-a-one")],
      result.OutOfDate
    );
    LangChange change = Assert.Single(result.Changes);
    Assert.Equal(("\"One\"", "\"Uno\""), (change.Old, change.New));
    Assert.Contains("\"block-a-one\": \"One\"", Pending("ru"));
    Assert.Empty(Lang.Set([Item("block-a-one", en: "Uno")]).Changes);
  }

  // Fails when a new key is taken with a language missing.
  [Fact]
  public void A_new_key_without_every_text_is_refused_by_name() {
    var result = Lang.Set([Item("new", en: "N", ru: "N")]);

    LangRefusal refusal = Assert.Single(result.Refusals);
    Assert.EndsWith("uk.json", refusal.File);
    Assert.Equal("new: a new key needs a uk text", refusal.Message);
    Assert.DoesNotContain("new", Pending("en"));
  }

  // Fails when the placeholders are counted and not compared as a set, or the staying texts are
  // left out.
  [Fact]
  public void Placeholders_that_differ_are_refused() {
    Assert.Equal(
      2,
      Lang.Set([Item("new", "{0} {1}", "{0} {0}", "{0} {0}")]).Refusals.Count
    );
    Assert.Equal(2, Lang.Set([Item("item-x", en: "{1}")]).Refusals.Count);
    Assert.NotEmpty(Lang.Set([Item("item-x", en: "{0:F1}")]).Refusals);
    Assert.Empty(Lang.Set([Item("item-x", en: "Ex {0}")]).Refusals);
  }

  // Fails when the plural forms are compared as placeholders.
  [Fact]
  public void Plural_forms_are_each_languages_own() =>
    Assert.Empty(
      Lang.Set([Item("new", "{p0:no a|# a}", "{p0:# б|# в}", "г")]).Refusals
    );

  // Fails when a key given twice is written twice.
  [Fact]
  public void A_repeated_key_is_refused() =>
    Assert.Contains(
      Lang.Set([All("new", "1"), All("new", "2")]).Refusals,
      r => r.Message == "new: repeated key"
    );

  // Fails when a bare key is taken as new while the files have it under a domain.
  [Fact]
  public void A_key_without_its_domain_is_refused_with_the_full_one() {
    LangRefusal refusal = Assert.Single(
      Lang.Set([All("held-b", "B")]).Refusals
    );

    Assert.Equal("held-b: the file spells it demo:held-b", refusal.Message);
    Assert.False(refusal.Address);
  }

  // Fails when a literal that spells the key, with or without the domain, does not stop it.
  [Theory]
  [InlineData("block-a-one")]
  [InlineData("demo:block-a-one")]
  public void Remove_is_refused_while_code_names_the_key(string literal) {
    _mod.Add("src/A.cs", $"class A {{ string k = \"{literal}\"; }}");

    var refused = Lang.Remove(["block-a-one"], false);
    Assert.Contains("--code-seen", Assert.Single(refused.Refusals).Message);
    Assert.Contains("block-a-one", Pending("en"));

    var done = Lang.Remove(["block-a-one"], true);
    Assert.Equal(1, Assert.Single(done.Dependents).Line);
    Assert.Equal(3, done.Changes.Count);
    Assert.DoesNotContain("block-a-one", Pending("uk"));
  }

  // Fails when JSON or a handbook page that names the key is passed over, or --code-seen lets it.
  [Theory]
  [InlineData(
    "assets/demo/config/handbook/01.json",
    "{\"title\": \"demo:block-a-one\"}"
  )]
  [InlineData("assets/demo/handbook/en/01.vtml", "<p>{{demo:block-a-one}}</p>")]
  public void Remove_is_refused_while_data_names_the_key(
    string file,
    string text
  ) {
    _mod.Add(file, text);

    Assert.Single(Lang.Remove(["block-a-one"], true).Refusals);
  }

  // Fails when a longer key counts as a spelling, or a literal prefix refuses the removal.
  [Fact]
  public void A_literal_prefix_is_shown_and_does_not_refuse() {
    _mod.Add(
      "src/A.cs",
      "class A { string k = \"block-a-\" + 1; string l = $\"demo:block-{2}\";\n"
        + "  // \"block-a-one\"\n  string m = \"block-a-one-more\"; }"
    );

    var result = Lang.Remove(["block-a-one"], false);

    Assert.Empty(result.Refusals);
    Assert.Equal(1, Assert.Single(result.Dependents).Line);
  }

  // Fails when a missing key is not reported as naming nothing.
  [Fact]
  public void Removing_a_key_no_file_has_names_nothing() =>
    Assert.True(Assert.Single(Lang.Remove(["gone"], false).Refusals).Address);

  // Fails when a rename moves the key, drops its text, takes a present name or passes over code.
  [Fact]
  public void Rename_keeps_text_and_place() {
    Assert.False(
      Lang.Rename("block-a-one", "item-x", false).Refusals.First().Address
    );
    Assert.NotEmpty(Lang.Rename("block-a-one", "held-b", false).Refusals);
    _mod.Add("tests/T.cs", "class T { string k = \"block-a-one\"; }");
    Assert.Single(Lang.Rename("block-a-one", "block-a-uno", false).Refusals);

    var result = Lang.Rename("block-a-one", "block-a-uno", true);

    Assert.Single(result.Dependents);
    Assert.StartsWith(
      "{\n  \"block-a-uno\": \"One\",\n  \"item-x\"",
      Pending("ru")
    );
  }

  // Fails when a wiki page of the repository that spells the key is not listed.
  [Fact]
  public void The_wiki_of_the_repository_is_searched() {
    _mod.Add(".git", "");
    _mod.Add("wiki/pages/a.md", "x\nSee `block-a-one`.");

    var result = Lang.Set([Item("block-a-one", en: "Uno")]);

    Assert.Equal(2, Assert.Single(result.Dependents).Line);
  }

  // Fails when a key that a file holds twice is edited.
  [Fact]
  public void A_key_a_file_holds_twice_is_refused() {
    _mod.Add(
      "assets/demo/lang/ru.json",
      "{\"twice\": \"1\", \"twice\": \"2\"}"
    );

    LangRefusal refusal = Assert.Single(Lang.Set([All("twice", "3")]).Refusals);

    Assert.EndsWith("ru.json", refusal.File);
    Assert.Equal("twice: repeated key", refusal.Message);
  }
}
