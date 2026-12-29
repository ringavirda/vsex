using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the game's handbook search lists first for the words a player types to find the mod: the
/// landing page of the guide, and the page of the blast furnace for its name.</summary>
public class HandbookSearchTests {
  private const string Domain = "iiex";
  private const string LandingPage = "iiex-ironworking";
  private const float TextPageWeightOffset = 1f;

  private sealed class ListedPage(
    string code,
    string category,
    string title,
    string text,
    float weightOffset
  ) : GuiHandbookPage {
    public override string PageCode => code;
    public override string CategoryCode => category;
    public override bool IsDuplicate => false;
    public override float SearchWeightOffset => weightOffset;

    public override PageText GetPageText() =>
      new() { Title = title.ToSearchFriendly(), Text = text };

    public override void RenderListEntryTo(
      ICoreClientAPI capi,
      float dt,
      double x,
      double y,
      double cellWidth,
      double cellHeight
    ) { }

    public override void Dispose() { }

    public override void ComposePage(
      GuiComposer detailViewGui,
      ElementBounds textBounds,
      ItemStack[] allstacks,
      ActionConsumable<string> openDetailPageFor
    ) { }
  }

  private static string ModLang =>
    Path.Combine(RepoPaths.Assets(Domain), "lang");

  private static Dictionary<string, string> Entries(string file) {
    var entries = new Dictionary<string, string>();
    if (File.Exists(file))
      foreach (
        JProperty p in JObject.Parse(File.ReadAllText(file)).Properties()
      )
        entries[p.Name] = (string?)p.Value ?? "";
    return entries;
  }

  private static string[] LaterPages =>
    [
      .. typeof(IiexReleases)
        .Assembly.GetCustomAttributes<ExReleasePagesAttribute>()
        .SelectMany(a => a.Names),
    ];

  private static List<GuiHandbookPage> Pages(string locale) {
    Dictionary<string, string> game = Entries(
      Path.Combine(
        VsAssemblyResolver.InstallPath!,
        "assets",
        "game",
        "lang",
        "en.json"
      )
    );
    foreach (
      (string key, string value) in Entries(
        Path.Combine(
          VsAssemblyResolver.InstallPath!,
          "assets",
          "game",
          "lang",
          locale + ".json"
        )
      )
    )
      game[key] = value;
    Dictionary<string, string> mod = Entries(
      Path.Combine(ModLang, locale + ".json")
    );

    var pages = new List<GuiHandbookPage>();
    foreach (
      (string key, string name) in game.Concat(mod)
        .Where(p => p.Key.StartsWith("item-") || p.Key.StartsWith("block-"))
    )
      pages.Add(new ListedPage(key, "stack", name, "", 0f));

    string handbook = Path.Combine(
      RepoPaths.Assets(Domain),
      "config",
      "handbook"
    );
    foreach (string file in Directory.GetFiles(handbook, "*.json")) {
      if (LaterPages.Contains(Path.GetFileNameWithoutExtension(file)))
        continue;
      JObject descriptor = JObject.Parse(File.ReadAllText(file));
      string title = mod[((string)descriptor["title"]!).Split(':')[^1]];
      string text = HandbookFiles.Texts(Domain, locale)[
        Path.GetFileNameWithoutExtension(file)
      ];
      pages.Add(
        new ListedPage(
          (string)descriptor["pageCode"]!,
          "guide",
          title,
          text,
          TextPageWeightOffset
        )
      );
    }

    return pages;
  }

  /// <summary>The page codes of the handbook's list for <paramref name="search"/> in the order the game shows
  /// them, from the game's own <c>GuiDialogHandbook.FilterItems</c> run over <paramref name="pages"/>.</summary>
  private static string[] Listed(
    IReadOnlyList<GuiHandbookPage> pages,
    string search
  ) {
    Type type = typeof(GuiDialogHandbook);
    object dialog = RuntimeHelpers.GetUninitializedObject(type);
    FieldInfo Field(string name) =>
      type.GetField(
        name,
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
      ) ?? throw new MissingFieldException(type.FullName, name);
    var shown = new List<IFlatListItem>();
    Field("allHandbookPages").SetValue(dialog, pages.ToList());
    Field("shownHandbookPages").SetValue(dialog, shown);
    Field("currentSearchText").SetValue(dialog, search);
    Field("loadingPagesAsync").SetValue(dialog, false);
    try {
      type.GetMethod(
            "FilterItems",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
          )!
        .Invoke(dialog, null);
    } catch (TargetInvocationException e)
        when (e.InnerException is NullReferenceException) {
      // The list is filled before the dialog sizes its scrollbar, which needs the composed gui.
    }

    return [.. shown.Cast<GuiHandbookPage>().Select(p => p.PageCode)];
  }

  // Fails when a search for the mod's words lists any page above the landing page: the landing page's title
  // holds the words, no other page's does.
  [Theory]
  [InlineData("en", "iron industry")]
  [InlineData("ru", "железная промышленность")]
  [InlineData("uk", "залізна промисловість")]
  public void The_mod_words_find_the_landing_page_first(
    string locale,
    string search
  ) {
    string[] listed = Listed(Pages(locale), search);
    Assert.Equal(LandingPage, listed.FirstOrDefault());
  }

  // Fails when a search for the furnace's name lists another page of the guide above its page.
  [Theory]
  [InlineData("en", "blast furnace")]
  [InlineData("ru", "доменная печь")]
  [InlineData("uk", "доменна піч")]
  public void The_furnace_name_finds_its_page_first_of_the_guide(
    string locale,
    string search
  ) {
    List<GuiHandbookPage> pages = Pages(locale);
    string[] guide =
    [
      .. pages.Where(p => p.CategoryCode == "guide").Select(p => p.PageCode),
    ];
    string[] listed = [.. Listed(pages, search).Where(guide.Contains)];
    Assert.Equal("iiex-blastfurnace", listed.FirstOrDefault());
  }
}
