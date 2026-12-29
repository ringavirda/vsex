using ExpandedLib.DevTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The <see cref="DevToolsConfig.AllowPlayRecorder"/> switch. Fails when its default is true.</summary>
public class DevToolsConfigTests {
  [Fact]
  public void Recorder_switch_is_off_in_DevToolsValues_before_Load() {
    Assert.False(DevToolsValues.AllowPlayRecorder);
  }
}
