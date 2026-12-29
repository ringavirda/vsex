using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every lang text a block of iiex can print in its block info stays within
/// <see cref="StatusLaw.MaxWidth"/> once its values are filled in, whether or not a setup reaches the state that
/// prints it.</summary>
public class StatusLineWidthTests {
  private const BindingFlags Declared =
    BindingFlags.Instance
    | BindingFlags.Static
    | BindingFlags.Public
    | BindingFlags.NonPublic
    | BindingFlags.DeclaredOnly;

  // The value every placeholder of a line is filled with.
  private const int Sample = 10;

  private static readonly Dictionary<string, string> Allowed = new();

  // The key of each line wider than the rule allows.
  private static readonly Dictionary<string, string> Known = new() {
    ["iiex:canal-content-slag"] = "worded past the width",
    ["iiex:castingbed-basin"] = "worded past the width",
    ["iiex:craftstep-bellyhelve-anvil-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-drill-spindle-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-drillingpress-frame-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-drillpress-basecone-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-drillpress-headcone-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-drillpress-headfittings-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-furnace-cokechargedoor-2"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-lathe-frame-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-mpenergy-flywheellarge-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-rollingmill-frame-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-rollingmill-standardscrape-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-shaper-ram-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-shaper-saddle-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-shaper-toolhead-1"] =
      "a step of a bench order, worded past the width",
    ["iiex:craftstep-shaper-toolhead-3"] =
      "a step of a bench order, worded past the width",
    ["iiex:hearthmetal-setfirst"] = "worded past the width",
    ["iiex:hollowfire-unlit"] = "worded past the width",
    ["iiex:ladle-info-outlet-blocked"] = "worded past the width",
    ["iiex:ladle-info-outlet-no-floor"] = "worded past the width",
    ["iiex:shaft-jammed"] = "worded past the width",
  };

  // The help key of every step a job or craft sequence file of iiex declares, and its progress companion: a bench
  // and the horn print them out of data, so no method names them.
  private static IEnumerable<string> StepKeys(
    IReadOnlyDictionary<string, string> texts
  ) =>
    new[] { "jobs", "craftsequences" }
      .SelectMany(folder =>
        Directory.GetFiles(
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "assets",
            "iiex",
            "config",
            folder
          ),
          "*.json",
          SearchOption.AllDirectories
        )
      )
      .SelectMany(path =>
        JObject.Parse(File.ReadAllText(path)).SelectTokens("$..help")
      )
      .SelectMany(help => new[] { (string)help!, (string)help! + "-progress" })
      .Where(texts.ContainsKey);

  // The lang keys of the step lines of iiex's data and of what its block info methods, and the iiex methods they
  // call, load; a loaded prefix ending in a dash stands for every key under it. A refusal's key is no block info.
  private static SortedSet<string> StatusKeys(
    IReadOnlyDictionary<string, string> texts
  ) {
    Assembly iiex = typeof(BlockEntityShear).Assembly;
    var open = new Stack<MethodBase>(
      iiex.GetTypes()
        .SelectMany(t => t.GetMethods(Declared))
        .Where(m =>
          m.Name
            is nameof(BlockEntity.GetBlockInfo)
              or nameof(Block.GetPlacedBlockInfo)
        )
    );
    var seen = new HashSet<MethodBase>(open);
    var keys = new SortedSet<string>(StepKeys(texts), StringComparer.Ordinal);
    while (open.TryPop(out MethodBase? method)) {
      byte[]? il = method.GetMethodBody()?.GetILAsByteArray();
      for (int i = 0; il != null && i + 4 < il.Length; i++) {
        int token = BitConverter.ToInt32(il, i + 1);
        try {
          if (il[i] == 0x72) {
            string text = method.Module.ResolveString(token);
            if (text.StartsWith("game:ingameerror-", StringComparison.Ordinal))
              continue;
            if (texts.ContainsKey(text))
              keys.Add(text);
            else if (
              text.EndsWith('-')
              && text.StartsWith("iiex:", StringComparison.Ordinal)
            )
              keys.UnionWith(
                texts.Keys.Where(k =>
                  k.StartsWith(text, StringComparison.Ordinal)
                )
              );
          } else if (il[i] is 0x28 or 0x6F or 0x73 or 0xFE) {
            if (il[i] == 0xFE) {
              if (il[i + 1] != 0x06 || i + 5 >= il.Length)
                continue;
              token = BitConverter.ToInt32(il, i + 2);
            }
            MethodBase? callee = method.Module.ResolveMethod(
              token,
              method.DeclaringType?.GetGenericArguments(),
              method.IsGenericMethod ? method.GetGenericArguments() : null
            );
            if (callee?.Module == method.Module && seen.Add(callee))
              open.Push(callee);
          }
        } catch (Exception e)
            when (e is ArgumentException or BadImageFormatException) { }
      }
    }
    return keys;
  }

  private static string Visible(string line) =>
    Regex.Replace(line, "<[^>]*>", "").Trim();

  // Fails when a status text grows past the width in a state no setup stands in (mutant: " - lighten the load or fit a
  // larger belt" put back on iiex:stroke-held-belt).
  [Fact]
  public void Every_status_line_fits_the_width_filled() {
    Dictionary<string, string> texts = ShippedLang.Texts("en");
    ProcessWords words = ShippedLang.Words("en", c => c);
    object[] values = [.. Enumerable.Repeat((object)Sample, 10)];
    SortedSet<string> keys = StatusKeys(texts);

    Premise.NotEmpty(keys, "status lines read from the block info methods");
    FindingLists.Assert(
      keys.SelectMany(key =>
        words
          .Say(key, values)
          .Split('\n')
          .Where(line => Visible(line).Length > StatusLaw.MaxWidth)
          .Select(line => $"{key} {Visible(line).Length}: {Visible(line)}")
      ),
      Allowed,
      Known,
      finding => finding[..finding.IndexOf(' ')]
    );
  }

  // Fails when the scan loses a line a block property picks, one another class words, or a step line of a job, craft
  // sequence or progress file (mutants: callees not read; a folder or the "-progress" key dropped from StepKeys).
  [Theory]
  [InlineData("iiex:stroke-held-belt")]
  [InlineData("iiex:shear-held-cold-noheater")]
  [InlineData("iiex:rollingmill-notice-passesshear")]
  [InlineData("iiex:craftstep-hornhoop-1")]
  [InlineData("iiex:craftstep-mpenergy-flywheel-1")]
  [InlineData("iiex:craftstep-gearcut-1-progress")]
  public void The_scan_reaches_the_lines_a_block_picks_outside_its_info_method(
    string key
  ) => Assert.Contains(key, StatusKeys(ShippedLang.Texts("en")));

  // Fails when a stall or wait line of the presses grows past the width in any shipped language (mutant: the old cure
  // put back on one of them in ru).
  [Theory]
  [InlineData("iiex:stroke-held")]
  [InlineData("iiex:stroke-held-belt")]
  [InlineData("iiex:stroke-held-cold")]
  [InlineData("iiex:shear-held-cold")]
  [InlineData("iiex:shear-held-cold-noheater")]
  [InlineData("iiex:shear-waiting")]
  public void A_stall_line_fits_the_width_in_every_language(string key) {
    foreach (string language in ShippedLang.Languages) {
      string line = ShippedLang.Words(language, c => c).Say(key, [10, 10]);
      Assert.NotEqual(key, line);
      Assert.True(
        line.Length <= StatusLaw.MaxWidth,
        $"{language} {line.Length}: {line}"
      );
    }
  }
}
