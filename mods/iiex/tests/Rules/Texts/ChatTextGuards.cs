using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every lang value iiex sends to chat is free of raw markup; the rule is
/// <see cref="ChatText"/>'.</summary>
[GuardOf(typeof(ChatText), nameof(ChatText.Check))]
public class ChatTextGuards {
  private static readonly Dictionary<string, string> Allowed = new();

  private static readonly Dictionary<string, string> KnownFindings = new();

  [Fact]
  public void Every_chat_value_is_free_of_raw_markup() {
    var (keys, findings) = ChatText.Check(
      "iiex",
      Path.Combine(RepoPaths.Mod("iiex"), "src"),
      Path.Combine(RepoPaths.Assets("iiex"), "lang")
    );

    Premise.NotEmpty(keys, "iiex chat call naming a lang key");
    FindingLists.Assert(findings, Allowed, KnownFindings);
  }
}
