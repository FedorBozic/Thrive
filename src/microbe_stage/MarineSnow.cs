using System;
using System.Collections.Generic;
using Godot;
using Xoshiro.PRNG32;

/// <summary>
///   A small, porous clump of detritus. The chunk rotates the whole three-dimensional structure.
///   Each form shares its geometry, while each physical chunk owns its dissolution material.
/// </summary>
public partial class MarineSnow : MultiMeshInstance3D
{
    private static readonly ChunkConfiguration.ChunkScene Detritus = new("res://src/microbe_stage/MarineSnow.tscn");
    private static readonly ChunkConfiguration.ChunkScene Algae = new("res://src/microbe_stage/MarineSnowAlgae.tscn");
    private static readonly ChunkConfiguration.ChunkScene Fibres = new("res://src/microbe_stage/MarineSnowFibres.tscn");

    private static readonly MultiMesh?[] Models = new MultiMesh[3];

    public enum Form
    {
        Detritus,
        Algae,
        Fibres,
    }

    private enum Kind
    {
        Matrix,
        Strand,
        Grain,
    }

    [Export]
    public Form Source { get; set; }

    public override void _Ready()
    {
        Multimesh = Models[(int)Source] ??= Build(Source);
    }

    // The patch still selects a donor from local and sinking material. Keep organelle scenes,
    // animation paths and their long convex hulls confined to intact organelles and fresh corpses.
    internal static ChunkConfiguration.ChunkScene FromSource(string path)
    {
        return path.GetFile() switch
        {
            "Chloroplast.tscn" or "NitrogenFixingPlastid.tscn" or "Chemoplast.tscn" => Algae,
            "Flagellum.tscn" or "Cilia.tscn" or "Pilus.tscn" => Fibres,
            _ => Detritus,
        };
    }

    private static MultiMesh Build(Form source)
    {
        var random = new XoShiRo128starstar(1123 + (int)source);
        var pieces = new List<Piece>(500);
        bool fibrous = source == Form.Fibres;
        int arms = fibrous ? 6 : 7;
        var previousStem = Vector3.Zero;

        // Several ragged arms meet in a loose core. Leave gaps between their tips, and
        // vary the amount of trapped pigment independently of the particle's orientation.
        for (int i = 0; i < arms; ++i)
        {
            float angle = MathF.Tau * (i + random.NextSingle() * 1.28f) / arms;
            var axis = new Vector3(MathF.Cos(angle), random.NextSingle() * 1.8f - 0.9f, MathF.Sin(angle)).Normalized();
            var point = Direction(random) * 0.14f;
            if (i > 0 && i % 3 != 0)
            {
                // Side branches start on the preceding stem so the clump is asymmetric.
                point += previousStem * 0.6f;
            }

            float length = 0.32f + random.NextSingle() * 0.45f;
            float density = 0.49f + random.NextSingle() * 0.48f;
            for (int j = 0; j < 4; ++j)
            {
                point += axis * (length * 0.25f) + Direction(random) * 0.13f;
                if (j == 1)
                    previousStem = point;

                float size = (fibrous ? 0.31f : 0.36f) * (0.74f + random.NextSingle() * 0.5f) * (1 - j * 0.07f);
                float pigment = density * (1 - 0.07f * j);
                pieces.Add(new Piece(point, size, Kind.Matrix, pigment));

                // Smaller tufts of transparent gel and minute inclusions at several scales.
                for (int k = 0; k < 4; ++k)
                {
                    var tip = point + Direction(random) * size * (0.36f + 0.82f * random.NextSingle());
                    float tuft = size * (0.19f + random.NextSingle() * 0.40f);
                    pieces.Add(new Piece(tip, tuft, Kind.Matrix, pigment * (0.23f + 0.77f * random.NextSingle())));

                    for (int n = 0; n < 3; ++n)
                    {
                        var position = tip + Direction(random) * tuft * random.NextSingle();
                        float radius = 0.007f + 0.032f * MathF.Pow(random.NextSingle(), 5);
                        pieces.Add(new Piece(position, radius, Kind.Grain, random.NextSingle()));
                    }
                }

                if (j == 3 || (fibrous && j >= 1))
                {
                    var strand = (axis + Direction(random) * 0.75f).Normalized();
                    float span = (fibrous ? 0.15f : 0.12f) * (0.6f + random.NextSingle());
                    pieces.Add(new Piece(point + strand * span, span, Kind.Strand, pigment, strand));
                }
            }
        }

        // Lay the fine detail over the matrix in one draw. The shader faces individual tufts
        // towards the microscope while the ends of the fibres stay attached as the body turns.
        pieces.Sort(static (a, b) => (int)a.Kind - (int)b.Kind);
        var mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One * 2 },
            InstanceCount = pieces.Count,
        };

        for (int i = 0; i < pieces.Count; ++i)
        {
            var piece = pieces[i];
            var axis = piece.Kind == Kind.Strand ? piece.Axis : Direction(random);
            var basis = new Basis(new Quaternion(Vector3.Right, axis)).Scaled(Vector3.One * piece.Size);
            mesh.SetInstanceTransform(i, new Transform3D(basis, piece.Position));
            mesh.SetInstanceCustomData(i, new Color((float)piece.Kind, random.NextSingle(), piece.Pigment,
                source == Form.Algae ? 1 : 0));
        }

        return mesh;
    }

    private static Vector3 Direction(Random random)
    {
        float y = random.NextSingle() * 2 - 1;
        float radius = MathF.Sqrt(1 - y * y);
        var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
        return new Vector3(radius * cos, y, radius * sin);
    }

    private readonly record struct Piece(Vector3 Position, float Size, Kind Kind, float Pigment,
        Vector3 Axis = default);
}
