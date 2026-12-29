using ExpandedLib.DevTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The <see cref="DevToolsConfig.AllowPlayRecorder"/> switch. Fails when its default is false.</summary>
public class DevToolsConfigTests {
  [Fact]
  public void Recorder_switch_is_on_in_DevToolsValues_before_Load() {
    Assert.True(DevToolsValues.AllowPlayRecorder);
  }
}
