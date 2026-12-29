using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

public class ProjectionDrawingTests {
  private sealed class Ref : MeshRef {
    public override bool Initialized => true;
  }

  // The render calls in order: the masks and blend as set, the atlas page bound and each mesh drawn.
  private static (
    ProjectionDrawing,
    IStandardShaderProgram,
    List<string>
  ) Drawing(params MeshRef[] meshes) {
    var calls = new List<string>();
    var render = Substitute.For<IRenderAPI>();
    render.ShaderUniforms.Returns(new DefaultShaderUniforms());
    render.CameraMatrixOriginf.Returns(Mat4f.Create());
    render
      .When(r =>
        r.GlColorMask(
          Arg.Any<bool>(),
          Arg.Any<bool>(),
          Arg.Any<bool>(),
          Arg.Any<bool>()
        )
      )
      .Do(c => calls.Add($"color {c[0]} {c[1]} {c[2]} {c[3]}"));
    render
      .When(r => r.GLDepthMask(Arg.Any<bool>()))
      .Do(c => calls.Add($"depth {c[0]}"));
    render
      .When(r => r.GlToggleBlend(Arg.Any<bool>(), Arg.Any<EnumBlendMode>()))
      .Do(c => calls.Add($"blend {c[0]}"));
    render
      .When(r => r.RenderMesh(Arg.Any<MeshRef>()))
      .Do(c => calls.Add($"mesh {System.Array.IndexOf(meshes, c[0])}"));
    var capi = Substitute.For<ICoreClientAPI>();
    capi.Render.Returns(render);
    var shader = Substitute.For<IStandardShaderProgram>();
    shader
      .When(s => s.BindTexture2D("tex", Arg.Any<int>(), Arg.Any<int>()))
      .Do(c => calls.Add($"page {c[1]}"));
    return (new ProjectionDrawing(capi), shader, calls);
  }

  private static List<string> Drawn(List<string> calls) =>
    calls.FindAll(c => c.StartsWith("mesh") || c.StartsWith("page"));

  // Fails when the blended pass is the only one, a part is blended before every part
  // has its depth, or a mask or the blend is left changed.
  [Fact]
  public void Projection_EveryPartLaysItsDepthBeforeAnyIsBlended() {
    MeshRef[] meshes = [new Ref(), new Ref()];
    (
      ProjectionDrawing drawing,
      IStandardShaderProgram shader,
      List<string> calls
    ) = Drawing(meshes);

    drawing.DrawProjected(
      shader,
      [new(meshes[0], 7, 0, 0, 0), new(meshes[1], 7, 1, 0, 0)],
      false
    );

    Assert.Equal(
      [
        "blend True",
        "color False False False False",
        "mesh 0",
        "mesh 1",
        "color True True True True",
        "depth False",
        "mesh 0",
        "mesh 1",
        "depth True",
        "blend False",
      ],
      calls.FindAll(c => !c.StartsWith("page"))
    );
  }

  // Fails when a mesh is bound to the first atlas page or to another mesh's page, or when the pages of one block
  // are drawn one at a time, each blended before the next has its depth.
  [Fact]
  public void Projection_EachPageOfABlockBindsItsOwnAtlasPage() {
    MeshRef[] meshes = [new Ref(), new Ref()];
    (
      ProjectionDrawing drawing,
      IStandardShaderProgram shader,
      List<string> calls
    ) = Drawing(meshes);

    drawing.DrawProjected(
      shader,
      new MultiTextureMeshRef(meshes, [7, 9]),
      false,
      0,
      0,
      0
    );

    Assert.Equal(
      [
        "page 7",
        "mesh 0",
        "page 9",
        "mesh 1",
        "page 7",
        "mesh 0",
        "page 9",
        "mesh 1",
      ],
      Drawn(calls)
    );
  }

  // Fails when a fit's mesh is uploaded as one mesh, which reads the first atlas page whatever it names, when it is
  // uploaded again while it stays, or when one left out is not disposed.
  [Fact]
  public void Projection_AFitsMeshIsDrawnPageByPage() {
    MeshRef[] meshes = [new Ref(), new Ref(), new Ref()];
    var render = Substitute.For<IRenderAPI>();
    render.ShaderUniforms.Returns(new DefaultShaderUniforms());
    render.CameraMatrixOriginf.Returns(Mat4f.Create());
    var calls = new List<string>();
    render
      .When(r => r.RenderMesh(Arg.Any<MeshRef>()))
      .Do(c => calls.Add($"mesh {System.Array.IndexOf(meshes, c[0])}"));
    var paged = new MeshData();
    var other = new MeshData();
    var uploaded = new MultiTextureMeshRef([meshes[0], meshes[1]], [7, 9]);
    render.UploadMultiTextureMesh(paged).Returns(uploaded);
    render
      .UploadMultiTextureMesh(other)
      .Returns(new MultiTextureMeshRef([meshes[2]], [11]));
    var capi = Substitute.For<ICoreClientAPI>();
    capi.Render.Returns(render);
    var shader = Substitute.For<IStandardShaderProgram>();
    shader
      .When(s => s.BindTexture2D("tex", Arg.Any<int>(), Arg.Any<int>()))
      .Do(c => calls.Add($"page {c[1]}"));
    var drawing = new ProjectionDrawing(capi);
    HandFitMesh[] fit = [new(paged, new Vec3d(0, 0, 0))];

    drawing.DrawFit(shader, fit, false, 0, 0, 0);
    drawing.DrawFit(shader, fit, false, 0, 0, 0);

    Assert.Equal(
      ["page 7", "mesh 0", "page 9", "mesh 1"],
      calls.GetRange(0, 4)
    );
    render.Received(1).UploadMultiTextureMesh(paged);
    Assert.False(uploaded.Disposed);

    drawing.DrawFit(shader, [new(other, new Vec3d(0, 0, 0))], false, 0, 0, 0);

    Assert.True(uploaded.Disposed);
  }

  // The view of an eye at `from` looking at `to`, over a space whose origin is the player's feet.
  private static float[] View(Vec3f from, Vec3f to) =>
    Mat4f.LookAt(
      Mat4f.Create(),
      [from.X, from.Y, from.Z],
      [to.X, to.Y, to.Z],
      [0, 1, 0]
    );

  private static double[] Apply(float[] m, double[] p) =>
    [
      .. Enumerable
        .Range(0, 3)
        .Select(r =>
          m[r] * p[0] + m[4 + r] * p[1] + m[8 + r] * p[2] + m[12 + r]
        ),
    ];

  // Fails when the points are scaled about the origin of the space in place of the eye: a face turned up between the
  // origin and the eye's height then stands behind its own depth, and every point leaves its place on screen.
  [Theory]
  [InlineData(0f, 1.7f, 0f)] // first person
  [InlineData(0.4f, 3.1f, 2.8f)] // third person
  public void Projection_AMovedPointIsNearerThanItsOwnFaceOnTheSameLine(
    float eyeX,
    float eyeY,
    float eyeZ
  ) {
    float[] view = View(new(eyeX, eyeY, eyeZ), new(0, 0.5f, -3));
    float[] moved = ProjectionDrawing.TowardsEye(view, 0.9995f);
    double[] eye = [eyeX, eyeY, eyeZ];
    // A point on a face and that face's normal.
    var faces = new List<(string Name, double[] At, double[] Normal)>();
    foreach (double far in new double[] { 1, 2, 3, 10 }) {
      faces.Add(($"top, low, {far}", [0.4, 0.1, -far], [0, 1, 0]));
      faces.Add(($"top, high, {far}", [-0.6, 1.4, -far], [0, 1, 0]));
      faces.Add(($"top at the feet, {far}", [0.2, 0, -far], [0, 1, 0]));
      faces.Add(($"bottom, {far}", [0.3, eyeY + 0.8, -far], [0, -1, 0]));
      faces.Add(($"side toward, {far}", [0.5, 0.6, -far], [0, 0, 1]));
      faces.Add(($"side left, {far}", [eyeX - 1, 0.9, -far], [1, 0, 0]));
      faces.Add(($"side right, {far}", [eyeX + 1, 0.9, -far], [-1, 0, 0]));
    }

    var wrong = new List<string>();
    foreach ((string name, double[] at, double[] normal) in faces) {
      double[] to = Apply(moved, at);
      double[] line = [.. to.Select((v, i) => v - eye[i])];
      // The share of the way to the moved point at which the line meets the face unmoved.
      double face =
        normal.Select((n, i) => n * (at[i] - eye[i])).Sum()
        / normal.Select((n, i) => n * line[i]).Sum();
      double[] was = Apply(view, at);
      double[] now = Apply(view, to);
      double shift = Math.Max(
        Math.Abs(now[0] / now[2] - was[0] / was[2]),
        Math.Abs(now[1] / now[2] - was[1] / was[2])
      );
      double length = Math.Sqrt(line.Sum(v => v * v));
      double nearer = (face - 1) * length;
      if (!(nearer > 1e-4 && nearer < 2e-3 * length) || shift > 1e-5)
        wrong.Add($"{name}: nearer by {nearer:F6}, screen shift {shift:F6}");
    }

    Assert.Empty(wrong);
  }

  // Fails when the blended pass is drawn before the depth pass or in its place, or when a part moves other than
  // straight towards the eye the shader's view matrix has, or so far that a one-voxel wall shows through.
  [Fact]
  public void Projection_TheBlendedPassIsScaledTowardsTheEye() {
    MeshRef[] meshes = [new Ref(), new Ref()];
    var shader = Substitute.For<IStandardShaderProgram>();
    double[] eye = [0.4, 1.7, -0.2];
    float[] view = View(new(0.4f, 1.7f, -0.2f), new(0, 0.5f, -3));
    var capi = Substitute.For<ICoreClientAPI>();
    var render = Substitute.For<IRenderAPI>();
    render.ShaderUniforms.Returns(new DefaultShaderUniforms());
    render.CameraMatrixOriginf.Returns(view);
    capi.Render.Returns(render);
    var drawing = new ProjectionDrawing(capi);
    var models = new List<float[]>();
    shader
      .When(s => s.ModelMatrix = Arg.Any<float[]>())
      .Do(c => models.Add([.. (float[])c[0]]));
    float[] turned = new Matrixf().Identity().RotateY(1).Values;

    drawing.DrawProjected(
      shader,
      [new(meshes[0], 7, 2, -1, 3), new(meshes[1], 7, -4, 5, -6, turned)],
      false
    );

    Assert.Equal(4, models.Count);
    for (int part = 0; part < 2; part++)
      foreach (double[] corner in new double[][] { [0, 0, 0], [1, 1, 1] }) {
        double[] depth = Apply(models[part], corner);
        double[] blended = Apply(models[part + 2], corner);
        double scale = (blended[0] - eye[0]) / (depth[0] - eye[0]);
        Assert.InRange(scale, 0.998, 0.9998);
        for (int i = 0; i < 3; i++)
          Assert.Equal(eye[i] + scale * (depth[i] - eye[i]), blended[i], 1e-5);
      }
  }

  // Fails when a fit's ghost is washed as a held machine's preview, or a held machine's preview as a fit's.
  [Theory]
  [InlineData(false, 1f, 0.1f)]
  [InlineData(true, 0.27f, 0.5f)]
  public void Projection_APartAboutToBeFittedIsWashedPale(
    bool refused,
    float green,
    float held
  ) {
    MeshRef[] meshes = [new Ref()];
    var render = Substitute.For<IRenderAPI>();
    render.ShaderUniforms.Returns(new DefaultShaderUniforms());
    render.CameraMatrixOriginf.Returns(Mat4f.Create());
    var part = new MeshData();
    var uploaded = new MultiTextureMeshRef(meshes, [7]);
    render.UploadMultiTextureMesh(part).Returns(uploaded);
    var capi = Substitute.For<ICoreClientAPI>();
    capi.Render.Returns(render);
    var shader = Substitute.For<IStandardShaderProgram>();
    // The shader's values have setters alone.
    float wash = 0;
    float tint = 0;
    shader
      .When(s => s.OverlayOpacity = Arg.Any<float>())
      .Do(c => wash = (float)c[0]);
    shader
      .When(s => s.RgbaTint = Arg.Any<Vec4f>())
      .Do(c => tint = ((Vec4f)c[0]).Y);
    var drawn = new List<(float Wash, float Green)>();
    render
      .When(r => r.RenderMesh(Arg.Any<MeshRef>()))
      .Do(_ => drawn.Add((wash, tint)));
    var drawing = new ProjectionDrawing(capi);

    drawing.DrawFit(shader, [new(part, new Vec3d(0, 0, 0))], refused, 0, 0, 0);
    drawing.DrawFitted(shader, uploaded, refused, 0, 0, 0);
    drawing.DrawProjected(shader, uploaded, refused, 0, 0, 0);

    Assert.Equal(
      [.. Enumerable.Repeat((0.55f, green), 4), (held, green), (held, green)],
      drawn
    );
  }
}
