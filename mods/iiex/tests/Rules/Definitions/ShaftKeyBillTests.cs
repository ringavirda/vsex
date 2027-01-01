using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every shipped block that asks a shaft key takes a small square half for it.</summary>
public class ShaftKeyBillTests {
  private static readonly string[] Paths =
  [
    "bbm/blower.json",
    "bbm/blowermirror.json",
    "iiex/forming/lathe.json",
    "iiex/forming/lathemirror.json",
    "iiex/mpenergy/bevel.json",
    "iiex/mpenergy/shaft.json",
    "iiex/mpenergy/shaftlinegear.json",
    "iiex/mpenergy/shaftpulley.json",
    "iiex/mpenergy/wallboxmain/brick.json",
    "iiex/mpenergy/wallboxmain/rock.json",
  ];

  public static TheoryData<string> Files => [.. Paths];

  private static string Folder(string domain) =>
    Path.Combine(RepoPaths.Assets(domain), "blocktypes");

  private static string[] Asked(string path) =>
    [
      .. JToken
        .Parse(File.ReadAllText(path))
        .SelectTokens("$..*")
        .OfType<JValue>()
        .Where(v => v.Parent is JProperty { Name: "code" or "fastener" })
        .Select(v => v.Value as string)
        .OfType<string>()
        .Where(code => code.Contains("shaftkey", StringComparison.Ordinal)),
    ];

  // Fails when a bill or a joint asks the shaft key alone, or takes the half of another bar with it (mutant: KeyCodes
  // without the half, or with squarebarhalf, and the assets written anew).
  [Theory]
  [MemberData(nameof(Files))]
  public void A_bill_that_asks_a_shaft_key_takes_a_small_square_half(
    string file
  ) {
    string[] parts = file.Split('/', 2);

    string[] asked = Asked(Path.Combine(Folder(parts[0]), parts[1]));

    Assert.NotEmpty(asked);
    Assert.All(
      asked,
      code => {
        Assert.True(WildcardUtil.Match(code, "iiex:shaftkey"), code);
        Assert.True(WildcardUtil.Match(code, "iiex:smallsquarehalf"), code);
        Assert.False(WildcardUtil.Match(code, "iiex:squarebarhalf"), code);
      }
    );
  }

  // Fails when a machine paid while its stage asked the shaft key alone gives no key back (mutant: formerCode taken
  // out of the blower's crank stage).
  [Fact]
  public void A_stage_paid_before_the_half_gives_back_its_key() {
    JToken[] stacks =
    [
      .. Paths
        .Select(file => file.Split('/', 2))
        .SelectMany(p =>
          JToken
            .Parse(File.ReadAllText(Path.Combine(Folder(p[0]), p[1])))
            .SelectTokens("$..requireStacks[*]")
        )
        .Where(s => ((string?)s["code"])?.Contains("shaftkey") == true),
    ];

    Assert.Equal(8, stacks.Length);
    Assert.All(
      stacks,
      s => Assert.Equal("iiex:shaftkey", (string?)s["formerCode"])
    );
  }

  // Fails when a block type that asks a shaft key is not in the list above (mutant: a row taken out of Paths).
  [Fact]
  public void The_list_holds_every_block_that_asks_a_shaft_key() {
    Assert.Equal(
      Paths.Order(StringComparer.Ordinal),
      new[] { "bbm", "iiex" }
        .SelectMany(domain =>
          Directory
            .GetFiles(Folder(domain), "*.json", SearchOption.AllDirectories)
            .Where(path => Asked(path).Length > 0)
            .Select(path =>
              domain
              + "/"
              + Path.GetRelativePath(Folder(domain), path).Replace('\\', '/')
            )
        )
        .Order(StringComparer.Ordinal)
    );
  }
}
