using System;
using Godot;

/// <summary>
///   Schematic side view at the preset abundance. Keep the cell horizontal like the live inspector.
/// </summary>
internal static class FlagellarIcon
{
    public static UpgradeIconButton.DrawIcon ForInjector(InjectorArrangement pattern)
    {
        return (canvas, centre, radius, colour) =>
        {
            var width = Math.Max(1.25f, radius * 0.056f);
            canvas.DrawArc(centre, radius * 0.78f, 0, MathF.Tau, 42, colour, width, true);
            switch (pattern)
            {
                case InjectorArrangement.Polar:
                    Port(0);
                    break;
                case InjectorArrangement.RearPolar:
                    Port(180);
                    break;
                case InjectorArrangement.Bipolar:
                    Port(0);
                    Port(180);
                    break;
                case InjectorArrangement.Lateral:
                {
                    Port(62);
                    Port(118);
                    Port(242);
                    Port(298);
                    break;
                }

                default:
                    for (int i = 0; i < 6; ++i)
                        Port(60 * i + (pattern == InjectorArrangement.Peritrichous ? 24 : 0));

                    break;
            }

            void Port(int degrees)
            {
                var axis = Vector2.Left.Rotated(float.DegreesToRadians(degrees)) * radius;
                canvas.DrawLine(centre + axis * 0.34f, centre + axis * 0.78f, colour, width * 2.5f, true);
                canvas.DrawLine(centre + axis * 0.78f, centre + axis, colour, width, true);
            }
        };
    }

    public static UpgradeIconButton.DrawIcon ForPili(PilusArrangement arrangement)
    {
        var settings = new PilusUpgrades(arrangement, arrangement == PilusArrangement.Polar ? 3 : 0);
        return For(settings.Layout.Arrangement, true, arrangement == PilusArrangement.Polar);
    }

    public static UpgradeIconButton.DrawIcon For(FlagellarArrangement pattern, bool pili = false, bool front = false)
    {
        return (canvas, centre, radius, colour) =>
        {
            bool singlePole = pattern is FlagellarArrangement.Monotrichous or FlagellarArrangement.Lophotrichous;
            bool rows = pattern is FlagellarArrangement.Lateral or FlagellarArrangement.Peritrichous;
            var along = front ? Vector2.Left : Vector2.Right;
            var origin = singlePole ? centre - along * radius * 0.31f : centre;
            float scale = singlePole || rows ? 1.3f : 1;
            var end = along * (radius * scale * 0.23f);
            float width = radius * scale * 0.25f;
            float stroke = Math.Max(1.25f, radius * 0.06f);

            canvas.DrawLine(origin - end, origin + end, colour, width * 2, true);
            canvas.DrawCircle(origin - end, width, colour, true, -1, true);
            canvas.DrawCircle(origin + end, width, colour, true, -1, true);

            switch (pattern)
            {
                case FlagellarArrangement.Lateral:
                    for (int i = 0; i < 4; ++i)
                        Tail(origin + (i < 2 ? end : -end), i % 2 == 0 ? -90 : 90, 0.84f);

                    break;
                case FlagellarArrangement.Equatorial:
                case FlagellarArrangement.Peritrichous:
                {
                    bool dispersed = pattern == FlagellarArrangement.Peritrichous;
                    for (int i = 0; i < 6; ++i)
                    {
                        int angle = 60 * i + (dispersed ? 30 : 0);
                        var anchor = dispersed ? origin + end * ((i % 3) - 1) : origin;
                        Tail(anchor, angle, dispersed ? 0.94f : 1);
                    }

                    break;
                }

                default:
                {
                    bool tuft = pattern is FlagellarArrangement.Lophotrichous or
                        FlagellarArrangement.Amphilophotrichous;
                    for (int i = 0; i < (singlePole ? 1 : 2); ++i)
                    {
                        var anchor = origin + (i == 0 ? end : -end);
                        Tail(anchor, 180 * i, singlePole ? 1.12f : 0.78f);
                        if (tuft)
                        {
                            Tail(anchor, 180 * i - 38, singlePole ? 1.06f : 0.78f);
                            Tail(anchor, 180 * i + 38, singlePole ? 1.06f : 0.78f);
                        }
                    }

                    break;
                }
            }

            void Tail(Vector2 anchor, int degrees, float length)
            {
                var axis = along.Rotated(float.DegreesToRadians(degrees));
                if (pili)
                {
                    var tip = anchor + axis * (length * radius);
                    canvas.DrawLine(anchor, tip, colour, stroke, true);
                    canvas.DrawCircle(tip, stroke, colour, true, -1, true);
                    return;
                }

                var points = new Vector2[19];
                for (int i = 0; i < points.Length; ++i)
                {
                    float t = i / (float)(points.Length - 1);
                    var wave = axis.Orthogonal() * (0.055f * MathF.Sin(t * 3 * MathF.PI));
                    points[i] = anchor + radius * (axis * (0.18f + (length - 0.18f) * t) + wave);
                }

                canvas.DrawPolyline(points, colour, stroke, true);
            }
        };
    }
}
