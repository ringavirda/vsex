using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

public class ShapeExtentsTests {
  [Fact]
  public void A_group_with_no_size_is_not_measured() {
    string path = Path.GetTempFileName();
    try {
      File.WriteAllText(
        path,
        """
        {"elements": [{"name": "Group", "from": [0, 0, 0], "to": [0, 0, 0], "children": [
          {"name": "Box", "from": [20, 4, 30], "to": [26, 5, 40]}]}]}
        """
      );

      Assert.Equal((6f, 1f, 10f), ShapeExtents.Of(path));
    } finally {
      File.Delete(path);
    }
  }
}
