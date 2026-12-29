using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The world creation screen opens before any mod's assets load: of a mod's lang files the game has read only
/// <c>assets/game/lang/worldconfig-&lt;language&gt;.json</c> by then.</summary>
public class WorldConfigLangTests {
  // Fails when an option's key is renamed in one language's file (mutation: "worldconfig-iiexBulkOre-Normal" to
  // "-normal" in worldconfig-en.json).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_world_setting_reads_as_text_before_a_world_loads(
    string language
  ) {
    string mod = Path.Combine(RepoPaths.Root, "mods", "iiex");
    var settings = (JArray)
      JObject.Parse(
        File.ReadAllText(Path.Combine(mod, "src", "worldconfig.json"))
      )["worldConfigAttributes"]!;
    var lang = new TranslationService(language, new RecordingLogger());
    lang.PreLoad(GamePaths.AssetsPath);
    lang.PreLoadModWorldConfig(mod, "iiex");

    string[] keys =
    [
      .. settings.SelectMany(s =>
        s["names"]!
          .Select(n => $"worldconfig-{s["code"]}-{n}")
          .Append($"worldattribute-{s["code"]}")
          .Append($"worldattribute-{s["code"]}-desc")
      ),
    ];

    Assert.NotEmpty(keys);
    Assert.Empty(keys.Where(k => lang.Get(k) == k));
  }
}
