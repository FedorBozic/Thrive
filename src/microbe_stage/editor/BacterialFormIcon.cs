using System;
using System.Collections.Generic;
using Godot;

/// <summary>
///   Small, volume-independent glyphs shared by the card and the tree. Use reference outlines
///   for planar forms and perspective cues where a projection would hide the distinction.
/// </summary>
public static class BacterialFormIcon
{
    public static UpgradeIconButton.DrawIcon For(BacterialForm form)
    {
        if (form == BacterialForm.Cube)
            return DrawCube;

        if (form == BacterialForm.Torus)
            return DrawRing;

        var points = new List<Vector2>();
        BacterialMorphology.Generate(points, default(MorphologySettings).ChangeForm(form));
        var bounds = new Rect2(points[0], Vector2.Zero);
        foreach (var point in points)
            bounds = bounds.Expand(point);

        var centre = bounds.GetCenter();
        float radius = 0;
        for (int i = 0; i < points.Count; ++i)
        {
            var p = points[i] - centre;
            if (form == BacterialForm.Disc)
                p.Y *= 0.48f;

            if (form == BacterialForm.Filament)
                p.X += 0.12f * bounds.Size.Y * MathF.Sin(6 * p.Y / bounds.Size.Y);

            if (form is BacterialForm.Rod or BacterialForm.Disc or BacterialForm.Filament)
                p = p.Rotated(form == BacterialForm.Disc ? -0.4f : 0.65f);

            radius = Math.Max(radius, p.Length());
            points[i] = p;
        }

        var fill = points.ToArray();
        if (form != BacterialForm.Mobius)
            points.Add(points[0]);

        var outline = points.ToArray();
        return (canvas, position, size, colour) =>
        {
            float scale = size / radius;
            canvas.DrawSetTransform(position, 0, Vector2.One * scale);
            float line = Math.Max(1.5f, size * 0.09f) / scale;
            if (form == BacterialForm.Mobius)
            {
                // Draw the two loops separately, omitting the cut used for the projected area.
                int half = outline.Length / 2;
                canvas.DrawPolyline(outline.AsSpan(0, half), colour, line, true);
                canvas.DrawPolyline(outline.AsSpan(half), colour, line, true);
                canvas.DrawLine(outline[half / 4], outline[outline.Length - half / 3], colour, line, true);
            }
            else
            {
                canvas.DrawColoredPolygon(fill, colour with { A = 0.17f });
                canvas.DrawPolyline(outline, colour, line, true);
                if (form == BacterialForm.Helix)
                {
                    // Mark the back turns of the coil.
                    for (int i = 0; i < outline.Length - 1; ++i)
                    {
                        if (outline[i].X < 0)
                            canvas.DrawLine(outline[i], outline[i + 1], colour.Darkened(0.55f), line, true);
                    }
                }
            }

            canvas.DrawSetTransform(Vector2.Zero);
        };
    }

    private static void DrawCube(CanvasItem canvas, Vector2 centre, float radius, Color colour)
    {
        var x = new Vector2(0.84f, 0.48f) * radius;
        var y = new Vector2(-x.X, x.Y);
        var z = Vector2.Up * radius;
        var top = centre + z;
        float width = radius * 0.1f;
        canvas.DrawColoredPolygon([top, top + x, centre, top + y], colour with { A = 0.32f });
        canvas.DrawColoredPolygon([top + y, centre, centre - z, centre + y], colour with { A = 0.15f });
        canvas.DrawPolyline([top, top + x, centre + x, centre - z, centre + y, top + y, top], colour, width, true);
        canvas.DrawPolyline([top + x, centre, top + y], colour, width, true);
        canvas.DrawLine(centre, centre - z, colour, width, true);
    }

    private static void DrawRing(CanvasItem canvas, Vector2 centre, float radius, Color colour)
    {
        canvas.DrawCircle(centre, radius * 0.74f, colour with { A = 0.18f }, false, radius * 0.5f, true);
        canvas.DrawCircle(centre, radius, colour, false, radius * 0.1f, true);
        canvas.DrawCircle(centre, radius * 0.48f, colour, false, radius * 0.1f, true);
    }
}
