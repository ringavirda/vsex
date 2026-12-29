using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests.Setups;

public class StatusKnownFileTests {
  // Fails when a comment or blank line is read as a finding (mutant: the comment filter dropped), or a line without a lane is accepted.
  [Fact]
  public void Each_known_line_carries_a_lane() {
    IReadOnlyDictionary<string, string> known = StatusKnownFile.From([
      "# header",
      "",
      "play-coke: lit with no coke\tF2 coke oven and calcining kiln",
    ]);

    KeyValuePair<string, string> line = Assert.Single(known);
    Assert.Equal("play-coke: lit with no coke", line.Key);
    Assert.Equal("F2 coke oven and calcining kiln", line.Value);
    Assert.Throws<FormatException>(() =>
      StatusKnownFile.From(["play-coke: lit with no coke"])
    );
  }

  // Fails when the file the setups read is missing or holds a line without a lane (mutant: the file deleted).
  [Fact]
  public void The_status_known_file_reads() =>
    Assert.NotNull(StatusKnownFile.Read());
}
