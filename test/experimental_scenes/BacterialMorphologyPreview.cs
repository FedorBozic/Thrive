using System;
using System.Buffers;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Matched pairs of swimming membranes. The upper row uses the original generator and the lower row
///   uses independent bacterial dimensions. Positions are scripted to isolate geometry from behaviour.
/// </summary>
public partial class BacterialMorphologyPreview : Node3D
{
    private readonly List<Membrane> samples = new();

    private float elapsed;

    public override void _Ready()
    {
        var parameters = SimulationParameters.Instance;
        var camera = GetNode<MicrobeCamera>("Camera");
        camera.Position = Vector3.Up * camera.CameraHeight;
        camera.SetBackground(parameters.GetBackground("ocean"));
        GetNode<MicrobeWorldEnvironment>("Environment").UpdateAmbientReflection(new Color(0.44f, 0.72f, 0.85f));

        using var scene = GD.Load<PackedScene>("res://src/microbe_stage/Membrane.tscn");
        AddPair(scene, Colors.Aquamarine, default, [new Hex(0, 0)]);
        AddPair(scene, Colors.LightSkyBlue, new MorphologySettings(25, 0, 0, 70),
            [new Hex(0, 0), new Hex(0, 1)]);
        AddPair(scene, Colors.Gold, new MorphologySettings(80, 0, 0, 270),
        [
            new Hex(0, -3), new Hex(0, -2), new Hex(0, -1), new Hex(0, 0),
            new Hex(0, 1), new Hex(0, 2), new Hex(0, 3),
        ]);
        AddPair(scene, Colors.LightGreen, new MorphologySettings(50, 10, 90, 310),
        [
            new Hex(2, -4), new Hex(1, -3), new Hex(0, -2), new Hex(-1, -1), new Hex(-1, 0),
            new Hex(-1, 1), new Hex(0, 1), new Hex(1, 1), new Hex(2, 1),
        ]);
        AddPair(scene, Colors.LightCoral, new MorphologySettings(65, 85, 0, 340),
        [
            new Hex(0, -3), new Hex(0, -2), new Hex(0, -1), new Hex(0, 0),
            new Hex(0, 1), new Hex(0, 2), new Hex(0, 3), new Hex(-1, 0), new Hex(1, 0),
        ]);
    }

    public override void _Process(double delta)
    {
        elapsed += (float)delta;
        for (int i = 0; i < samples.Count; ++i)
        {
            int column = i / 2;
            float phase = elapsed + column * 1.7f;
            float x = (column - 2) * 5.1f + 0.38f * MathF.Sin(phase);
            float z = (i % 2 == 0 ? -4.2f : 4.2f) + 0.38f * MathF.Cos(phase);
            samples[i].Position = new Vector3(x, 0, z);
            samples[i].Rotation = new Vector3(0, 0.23f * MathF.Sin(phase), 0);
        }
    }

    private void AddPair(PackedScene scene, Color colour, MorphologySettings morphology, Hex[] layout)
    {
        var center = Vector3.Zero;
        foreach (var hex in layout)
            center += Hex.AxialToCartesian(hex);

        center /= layout.Length;
        var type = SimulationParameters.Instance.GetMembrane("single");
        for (int row = 0; row < 2; ++row)
        {
            var positions = ArrayPool<Vector2>.Shared.Rent(layout.Length);
            for (int i = 0; i < layout.Length; ++i)
            {
                var point = Hex.AxialToCartesian(layout[i]) - center;
                positions[i] = new Vector2(point.X, point.Z);
            }

            var generator = MembraneShapeGenerator.GetThreadSpecificGenerator();
            var data = generator.GenerateMicrobeShape(positions, layout.Length, type, isBacteria: row == 1,
                morphology: morphology);
            var shape = PhysicsShape.GetOrCreateMicrobeShape(data.Vertices2D, data.VertexCount, 1000, true);
            GD.Print($"Sample {samples.Count / 2}, row {row}, mass {shape.GetMass()}, radius {data.Radius}");

            var membrane = scene.Instantiate<Membrane>();
            membrane.MembraneData = data;
            membrane.Scale = Vector3.One * Constants.BACTERIA_CELL_SCALE;
            membrane.WigglyNess = 0.38f;
            membrane.MembraneShaderMaterial!.SetShaderParameter("tint", Membrane.MembraneTintFromSpeciesColour(colour));
            AddChild(membrane);
            samples.Add(membrane);
        }
    }
}
