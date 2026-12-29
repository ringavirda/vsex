using System;
using Xunit;

namespace IronIndustryExpanded.Tests;

public class KnownViewFindingsTests {
  // Fails when a row with no task, or one naming a task other than IGf2, IGf3 or IGf4, is accepted.
  [Theory]
  [InlineData("reads 0.48")]
  [InlineData("IGf1: reads 0.48")]
  public void A_row_without_a_task_is_refused(string value) {
    var ex = Assert.Throws<InvalidOperationException>(() =>
      KnownViewFindings.Parse($"{{\"iiex:a [x] G3 b\": \"{value}\"}}")
    );
    Assert.Contains("iiex:a [x] G3 b", ex.Message);
  }

  // Fails when a row naming IGf2, IGf3 or IGf4 is refused.
  [Fact]
  public void A_row_with_a_task_is_read() {
    var rows = KnownViewFindings.Parse(
      "{\"iiex:a [x] G3 b\": \"IGf2: reads 0.48\", \"iiex:c [x] G15 d\": \"IGf3: held\", \"iiex:e [x] G16 f\": \"IGf4: held\"}"
    );
    Assert.Equal(3, rows.Count);
  }
}
