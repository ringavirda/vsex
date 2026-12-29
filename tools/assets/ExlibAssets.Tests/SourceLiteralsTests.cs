using System.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public class SourceLiteralsTests {
  // Fails when a comment or a char opens a literal, or a verbatim, raw or interpolated one is
  // read as a plain one.
  [Fact]
  public void The_quoted_literals_and_no_others() {
    string code = """"
      // "no"
      /* "no" */
      var c = '"'; var a = "a\"b";
      var v = @"c""d\";
      var i = $"e-{x["f"]}g{{h}}";
      var r = """
        i"j
        """;
      """";

    var found = SourceLiterals.In("x.cs", code);

    Assert.Equal(
      ["a\"b", "c\"d\\", "e-", "f", "g{h}"],
      found.Take(5).Select(l => l.Value)
    );
    Assert.Equal("i\"j", found[5].Value.Trim());
    Assert.Equal([3, 4, 5, 5, 5, 6], found.Select(l => l.Line));
  }

  // Fails when an apostrophe or a quote on a preprocessor line opens a literal.
  [Fact]
  public void A_preprocessor_line_holds_no_literal() {
    string code = """"
      #region The client's "drawing"
      var a = "a";
      #endregion
      """";

    Assert.Equal(["a"], SourceLiterals.In("x.cs", code).Select(l => l.Value));
  }

  // Fails when build output under src or tests is read.
  [Fact]
  public void Build_output_is_left_out() {
    using var mod = new TempMod();
    mod.Add("src/A.cs", "var a = \"src\";");
    mod.Add("src/obj/B.cs", "var b = \"obj\";");
    mod.Add("tests/bin/C.cs", "var c = \"bin\";");

    Assert.Equal(["src"], SourceLiterals.Read(mod.Root).Select(l => l.Value));
  }
}
