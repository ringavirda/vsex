using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The piece in work of the fastener benches carries a texture code of its own, so it can glow by its heat
/// without the machine round it doing so.</summary>
public class PieceGlowTests {
  private static JObject Shape(string name) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          name + ".json"
        )
      )
    );

  private static void Walk(
    JToken elements,
    bool inPiece,
    System.Action<bool, string> visit
  ) {
    foreach (JToken element in elements) {
      string name = (string)element["name"]!;
      bool piece = inPiece || name.StartsWith("Piece");
      foreach (
        JToken face in element["faces"]
          ?.Children<JProperty>()
          .Select(f => f.Value)
          ?? new JArray()
      )
        visit(piece, (string)face["texture"]!);
      Walk(element["children"] ?? new JArray(), piece, visit);
    }
  }

  // Fails when a piece element is drawn with the machine's iron texture (mutant: a piece face back on #iron5) or a
  // machine element takes the piece's code (mutant: a frame face on #piece).
  [Theory]
  [InlineData("riveter")]
  [InlineData("nailcutter")]
  [InlineData("boltcutter")]
  public void Only_the_piece_elements_take_the_piece_texture(string machine) {
    JObject shape = Shape(machine);
    int pieceFaces = 0;

    Walk(
      shape["elements"]!,
      false,
      (piece, texture) => {
        if (piece) {
          pieceFaces++;
          Assert.NotEqual("#iron5", texture);
        } else
          Assert.NotEqual("#piece", texture);
      }
    );

    Assert.True(pieceFaces > 0);
    Assert.Equal(
      (string)shape["textures"]!["iron5"]!,
      (string)shape["textures"]!["piece"]!
    );
  }

  // Fails when the source answers the piece code from the block (mutant: the source answers every code from inner).
  [Fact]
  public void The_piece_code_is_answered_by_the_hot_source_and_the_rest_by_the_block() {
    var inner = Substitute.For<ITexPositionSource>();
    var hot = Substitute.For<ITexPositionSource>();
    var cold = new TextureAtlasPosition();
    var glowing = new TextureAtlasPosition();
    var cast = new TextureAtlasPosition();
    inner["piece"].Returns(cold);
    inner["cast-iron1"].Returns(cast);
    hot["piece"].Returns(glowing);

    var source = new PieceTextureSource(inner, hot);

    Assert.Same(glowing, source["piece"]);
    Assert.Same(cast, source["cast-iron1"]);
  }
}
