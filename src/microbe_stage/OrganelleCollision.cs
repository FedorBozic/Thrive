using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

/// <summary>
///   Builds rigid collision geometry in the same local frame as the free-floating organelle.
///   Only the main-thread shape loader accesses the Godot scene, and only on a cache miss.
/// </summary>
internal static class OrganelleCollision
{
    private const float MinimumThickness = 0.01f;

    public static PhysicsShape GetOrCreate(string path, float scale, float density, float fallbackRadius)
    {
        var cache = ProceduralDataCache.Instance;
        var cached = cache.ReadLoadedShape(path, density, scale);
        if (cached != null)
            return cached;

        var scene = GD.Load<PackedScene>(path);
        var model = scene?.Instantiate<Node3D>();
        PhysicsShape? shape = null;
        if (model != null)
        {
            try
            {
                if (model is OrganelleMeshWithChildren organelle)
                    organelle.PrepareAsChunk();

                shape = Build(model, scale, density);
            }
            finally
            {
                model.Free();
            }
        }

        if (shape == null)
        {
            GD.PrintErr("No volumetric mesh for organelle collision, using fallback sphere: ", path);
            shape = PhysicsShape.CreateSphere(Math.Max(0.05f, fallbackRadius), density);
        }

        cache.WriteLoadedShape(path, density, shape, scale);
        return shape;
    }

    private static PhysicsShape? Build(Node3D model, float scale, float density)
    {
        var points = new List<Vector3>();
        var transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * scale), Vector3.Zero);
        if (model is MeshInstance3D { Mesh: { } mesh, MaterialOverride: ShaderMaterial material } instance)
        {
            var shader = material.Shader.ResourcePath;
            bool mitochondrion = shader == "res://shaders/Mitochondrion.gdshader";
            bool chloroplast = shader == "res://shaders/Chloroplast.gdshader";
            bool vacuole = shader == "res://shaders/Vacuole.gdshader";
            if (mitochondrion || chloroplast || vacuole)
            {
                // The two curved models run along mesh-local X. Split before applying the scene rotation.
                // Project the cut edges onto a shared cross section to avoid a seam between the hulls.
                float phase = instance.GetInstanceShaderParameter("variation").AsVector2().X;
                var local = transform * instance.Transform;
                var other = new List<Vector3>();
                for (int surface = 0; surface < mesh.GetSurfaceCount(); ++surface)
                {
                    using var arrays = mesh.SurfaceGetArrays(surface);
                    var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    if (vacuole)
                    {
                        foreach (var vertex in vertices)
                            points.Add(local * RestPose(vertex, phase, false, true));

                        continue;
                    }

                    // The two chloroplast and mitochondrial shaders encode the outer envelope in red.
                    // Skip the dense internal geometry and process each indexed vertex just once.
                    var colours = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                    for (int i = 0; i < vertices.Length; ++i)
                    {
                        if (colours[i].R > 0.1f)
                            continue;

                        var vertex = vertices[i];
                        var point = local * RestPose(vertex, phase, mitochondrion, false);
                        if (vertex.X <= 0)
                            points.Add(point);

                        if (vertex.X >= 0)
                            other.Add(point);
                    }

                    var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        if (colours[indices[i]].R > 0.1f)
                            continue;

                        for (int j = 0; j < 3; ++j)
                        {
                            var a = vertices[indices[i + j]];
                            var b = vertices[indices[i + (j + 1) % 3]];
                            if (a.X * b.X >= 0)
                                continue;

                            var cut = a.Lerp(b, a.X / (a.X - b.X));
                            var edge = local * RestPose(cut, phase, mitochondrion, false);
                            points.Add(edge);
                            other.Add(edge);
                        }
                    }
                }

                if (vacuole)
                    return Hull(points, density);

                using var first = Hull(points, density);
                using var second = Hull(other, density);
                if (first != null && second != null)
                {
                    return PhysicsShape.CreateCombinedShapeStatic(
                    [
                        (first, Vector3.Zero, Quaternion.Identity),
                        (second, Vector3.Zero, Quaternion.Identity),
                    ]);
                }

                points.AddRange(other);
                return Hull(points, density);
            }
        }

        CollectVertices(model, transform, points);
        return Hull(points, density);
    }

    // Match the time-independent parts of MitochondrialMotion.gdshaderinc and the three vertex shaders.
    // Internal folds, fluid slosh and small animated ripples don't change a rigid body's inertia.
    private static Vector3 RestPose(Vector3 point, float phase, bool mitochondrion, bool vacuole)
    {
        float width;
        if (vacuole)
        {
            float stretch = 1 + 0.075f * MathF.Cos(phase);
            point *= new Vector3(stretch, 0.84f, 0.94f / stretch);
            width = 1 + 0.14f * MathF.Sin(phase * 2) * point.X;
        }
        else
        {
            width = mitochondrion ? 1 + 0.085f * MathF.Sin(phase * 1.9f + point.X * 2.6f) :
                1 + 0.078f * MathF.Sin(point.X * 2.9f + phase);
        }

        point.Y *= width;
        point.Z = point.Z * width + 0.17f * MathF.Sin(phase) * (point.X * point.X - 0.86f);
        return point.Rotated(Vector3.Up, 0.028f * MathF.Sin(phase * 2.1f));
    }

    private static void CollectVertices(Node3D node, Transform3D parent, List<Vector3> points)
    {
        if (!node.Visible)
            return;

        var transform = parent * node.Transform;
        if (node is MeshInstance3D { Mesh: { } mesh })
        {
            for (int i = 0; i < mesh.GetSurfaceCount(); ++i)
            {
                using var arrays = mesh.SurfaceGetArrays(i);
                foreach (var vertex in arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                    points.Add(transform * vertex);
            }
        }

        foreach (var child in node.GetChildren())
        {
            if (child is Node3D spatial)
                CollectVertices(spatial, transform, points);
        }
    }

    private static PhysicsShape? Hull(List<Vector3> points, float density)
    {
        if (points.Count < 4)
            return null;

        // Sample support points in 98 directions on a cube. This bounds Jolt's input even for a
        // detailed nuclear envelope and removes internal geometry without depending on triangle order.
        var source = CollectionsMarshal.AsSpan(points);
        Span<Vector3> vertices = stackalloc Vector3[98];
        int count = 0;
        for (int x = -2; x <= 2; ++x)
        {
            for (int y = -2; y <= 2; ++y)
            {
                for (int z = -2; z <= 2; ++z)
                {
                    if (Math.Abs(x) < 2 && Math.Abs(y) < 2 && Math.Abs(z) < 2)
                        continue;

                    var direction = new Vector3(x, y, z);
                    var best = source[0];
                    float support = best.Dot(direction);
                    foreach (var point in source)
                    {
                        float projection = point.Dot(direction);
                        if (projection > support)
                        {
                            best = point;
                            support = projection;
                        }
                    }

                    if (!vertices[..count].Contains(best))
                        vertices[count++] = best;
                }
            }
        }

        if (!HasVolume(vertices[..count]))
            return null;

        Span<JVecF3> native = stackalloc JVecF3[count];
        for (int i = 0; i < count; ++i)
            native[i] = new JVecF3(vertices[i]);

        return PhysicsShape.CreateConvexHull(native, density, 0.005f);
    }

    private static bool HasVolume(ReadOnlySpan<Vector3> vertices)
    {
        if (vertices.Length < 4)
            return false;

        // Find a line, then a triangle, then a point off its plane. A positive AABB alone doesn't
        // rule out a tilted flat mesh, which would assert in the native convex hull builder.
        var origin = vertices[0];
        var edge = Vector3.Zero;
        foreach (var vertex in vertices)
        {
            if (!vertex.IsFinite())
                return false;

            var offset = vertex - origin;
            if (offset.LengthSquared() > edge.LengthSquared())
                edge = offset;
        }

        if (edge.Length() < MinimumThickness)
            return false;

        edge = edge.Normalized();
        var normal = Vector3.Zero;
        foreach (var vertex in vertices)
        {
            var cross = edge.Cross(vertex - origin);
            if (cross.LengthSquared() > normal.LengthSquared())
                normal = cross;
        }

        if (normal.Length() < MinimumThickness)
            return false;

        normal = normal.Normalized();
        foreach (var vertex in vertices)
        {
            if (Math.Abs(normal.Dot(vertex - origin)) > MinimumThickness)
                return true;
        }

        return false;
    }
}
