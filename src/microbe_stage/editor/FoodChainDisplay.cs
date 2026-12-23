using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoEvo;
using Godot;
using Sugiyama;
using FoodKind = AutoEvo.RunResults.FoodKind;
using FoodSource = AutoEvo.RunResults.FoodSource;

/// <summary>
///   Displays a food chain from auto-evo results in the GUI for the player to inspect. This node should be put inside
///   a <see cref="DraggableScrollContainer"/> to allow big food chains to be viewed
/// </summary>
public partial class FoodChainDisplay : Control
{
    private readonly List<GraphNode> graphNodes = new();

    private readonly List<(Control Consumer, Control Source, float Share, bool Host)> lines = new();

    private Task<Dictionary<GraphNode, Vector2>>? pendingLayout;

#pragma warning disable CA2213
    private PackedScene speciesResultButtonScene = null!;
    private PackedScene resourceScene = null!;
#pragma warning restore CA2213

    private RunResults? lastResults;
    private Patch? lastPatch;

    [Signal]
    public delegate void SpeciesSelectedEventHandler(uint id);

    [Export]
    public Vector2 Margin { get; set; } = new(10, 5);

    [Export]
    public Vector2 EstimatedSpeciesButtonSize { get; set; } = new(110, 92);

    public override void _Ready()
    {
        speciesResultButtonScene = GD.Load<PackedScene>("res://src/microbe_stage/editor/SpeciesResultButton.tscn");
        resourceScene = GD.Load<PackedScene>("res://src/microbe_stage/editor/FoodChainResource.tscn");
    }

    public override void _Process(double delta)
    {
        if (pendingLayout is { IsCompleted: true } layoutTask)
        {
            pendingLayout = null;

            try
            {
                foreach (var (node, position) in layoutTask.GetAwaiter().GetResult())
                {
                    node.ReportComputedGraphPosition(position);
                }

                ApplyGraphPositions();
                Invoke.Instance.Queue(CenterOnGraph);
                CreateLines();
            }
            catch (Exception e)
            {
                GD.PrintErr("Food chain graph layout failed: ", e);
            }
        }
    }

    public override void _Draw()
    {
        base._Draw();

        // Keep the layout rooted at consumers, but draw arrows in the direction energy travels.
        Button? focus = null;
        foreach (var node in graphNodes)
        {
            if (node.CreatedControl is not Button button)
                continue;

            if (button.IsHovered())
            {
                focus = button;
                break;
            }

            if (button.HasFocus())
                focus = button;
        }

        // A pair can hunt each other. Inspect one diet at a time to disambiguate the two directions.
        foreach (var (consumer, source, share, host) in lines)
        {
            if (focus != null && focus != consumer)
                continue;

            var start = source.GetRect().GetCenter();
            var end = consumer.GetRect().GetCenter();
            var direction = start.DirectionTo(end);
            if (direction == Vector2.Zero)
                continue;

            var colour = LinkColour(source, host);
            if (focus == null && lines.Count > 8)
                colour.A = 0.16f + 0.84f * MathF.Sqrt(share);

            // Stop outside the consumer button. Thickness measures the fraction of its local diet.
            var extent = consumer.Size * 0.5f;
            float radius = Math.Min(extent.X / Math.Abs(direction.X), extent.Y / Math.Abs(direction.Y));
            var tip = end - direction * (radius + 2);
            var tail = tip - direction * 12;
            var side = direction.Orthogonal() * 6;
            DrawLine(start, tail, colour, 1.5f + 4 * share, true);
            DrawColoredPolygon([tip, tail + side, tail - side], colour);
        }

        // On busy webs, position each percentage by its source so even a many-prey diet stays readable.
        if (lines.Count > 8 && focus == null)
            return;

        var font = GetThemeDefaultFont();
        var format = Localization.Translate("PERCENTAGE_VALUE");
        foreach (var (consumer, source, share, host) in lines)
        {
            if (focus != null && focus != consumer)
                continue;

            var text = format.FormatSafe(share < 0.0001f ? "<0.01" : (100 * share).ToString("0.##"));
            var size = font.GetStringSize(text, fontSize: 14);
            var centre = source.GetRect().GetCenter();
            if (focus == null)
            {
                centre = centre.Lerp(consumer.GetRect().GetCenter(), 0.5f);
            }
            else
            {
                centre.Y -= (source.Size.Y + size.Y) * 0.5f + 6;
            }

            DrawRect(new Rect2(centre - size * 0.5f, size).Grow(3), new Color(0.03f, 0.10f, 0.13f, 0.96f));
            DrawString(font, centre + new Vector2(-size.X * 0.5f, font.GetAscent(14) - size.Y * 0.5f),
                text, fontSize: 14, modulate: LinkColour(source, host));
        }
    }

    public void DisplayFoodChainIfRequired(RunResults autoEvoResults, Patch forPatch)
    {
        if (autoEvoResults == lastResults && forPatch == lastPatch)
            return;

        lastResults = autoEvoResults;
        lastPatch = forPatch;

        // A layout from a previous patch may still be finishing on a worker.
        pendingLayout = null;
        graphNodes.Clear();
        lines.Clear();
        this.QueueFreeChildren();
        QueueRedraw();

        var residents = new Dictionary<Species, GraphNode>(ReferenceEqualityComparer.Instance);
        foreach (var result in autoEvoResults.FoodChainResidents(forPatch))
        {
            var node = new GraphNode(result);
            residents.Add(result.Species, node);
            graphNodes.Add(node);
        }

        if (graphNodes.Count == 0)
        {
            CustomMinimumSize = Margin;
            AddChild(new Label
            {
                Text = Localization.Translate("NO_DATA_TO_SHOW"),
                Size = Margin,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            Invoke.Instance.Queue(CenterOnGraph);
            return;
        }

        var resources = new Dictionary<FoodSource, GraphNode>();
        foreach (var (species, consumer) in residents)
        {
            if (!autoEvoResults.GetPatchEnergyResults(species).TryGetValue(forPatch, out var energy))
                continue;

            double total = energy.FoodEnergy.Values.Sum(e => (double)e);
            foreach (var (source, amount) in energy.FoodEnergy)
            {
                GraphNode? provider;
                if (source.Provider != null)
                {
                    if (!residents.TryGetValue(source.Provider, out provider) || provider == consumer)
                        continue;
                }
                else if (!resources.TryGetValue(source, out provider))
                {
                    provider = new GraphNode(source);
                    graphNodes.Add(provider);
                    resources.Add(source, provider);
                }

                consumer.Links.Add((provider, (float)(amount / total), source.Kind == FoodKind.Host));
            }
        }

        GenerateGraphGraphics(autoEvoResults, forPatch);
        StartGraphLayout();
    }

    public Species? FindSpecies(uint id)
    {
        return graphNodes.FirstOrDefault(n => n.Result?.Species.ID == id)?.Result?.Species;
    }

    public Vector2 CalculateAverageNodePosition()
    {
        if (graphNodes.Count == 0)
            return Vector2.Zero;

        var position = Vector2.Zero;

        foreach (var node in graphNodes)
        {
            if (node.CreatedControl != null)
            {
                position += node.CreatedControl.GetRect().GetCenter();
            }
        }

        return position / graphNodes.Count;
    }

    private static Color LinkColour(Control source, bool host)
    {
        return host ? Colors.Gold : source is SpeciesResultButton ? Colors.Coral : Colors.Aquamarine;
    }

    private static Dictionary<GraphNode, Vector2> ComputeGraphLayout(
        List<(GraphNode Node, string Id, Vector2 Size)> layoutInputs, Vector2 margin)
    {
        var nodeIds = new Dictionary<GraphNode, string>(layoutInputs.Count);
        var layoutNodes = new List<LayoutNode>(layoutInputs.Count);
        var layoutEdges = new List<LayoutEdge>();

        // To get nice uniform spacing, we fake the size of all nodes to be the biggest one
        Vector2 nodeSize = new Vector2(0, 0);
        foreach (var (_, _, size) in layoutInputs)
        {
            nodeSize = nodeSize.Max(size);
        }

        foreach (var (node, id, _) in layoutInputs)
        {
            nodeIds.Add(node, id);
            layoutNodes.Add(new LayoutNode(id, nodeSize.X, nodeSize.Y));
        }

        foreach (var (source, _, _) in layoutInputs)
        {
            foreach (var (target, _, _) in source.Links)
            {
                layoutEdges.Add(new LayoutEdge(nodeIds[source], nodeIds[target]));
            }
        }

        // TD keeps the same visual orientation as the old BottomToTop GraphShape layout.
        var graph = new LayoutGraph(Sugiyama.LayoutDirection.TD, layoutNodes, layoutEdges, []);

        // Set an absolute deadline of 15 seconds to not totally freeze the game.
        using var cancellationSource = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var result = SugiyamaLayout.Compute(graph, new LayoutOptions
        {
            Padding = 0,
            NodeSpacing = 2 + nodeSize.X,
            LayerSpacing = 150,
            SeparateComponents = true,
            CancellationToken = cancellationSource.Token,
        });

        var positions = new Dictionary<string, LayoutNodeResult>(result.Nodes.Count);
        foreach (var node in result.Nodes)
        {
            positions.Add(node.Id, node);
        }

        var computedPositions = new Dictionary<GraphNode, Vector2>(layoutInputs.Count);
        foreach (var (node, id, _) in layoutInputs)
        {
            if (!positions.TryGetValue(id, out var position))
                continue;

            // Coordinates are in real range, so no need to change them. But we apply an offset
            // to get things more even in the display margins.
            computedPositions.Add(node,
                new Vector2((float)Math.Round(position.X), (float)Math.Round(position.Y)) + margin);
        }

        return computedPositions;
    }

    private void StartGraphLayout()
    {
        lines.Clear();
        QueueRedraw();

        var layoutInputs = new List<(GraphNode Node, string Id, Vector2 Size)>(graphNodes.Count);
        for (int i = 0; i < graphNodes.Count; ++i)
        {
            var node = graphNodes[i];
            layoutInputs.Add((node, $"node_{i}", node.GetControlSize()));
        }

        var margin = Margin * 0.5f;
        var layoutTask = new Task<Dictionary<GraphNode, Vector2>>(() => ComputeGraphLayout(layoutInputs, margin));
        pendingLayout = layoutTask;
        TaskExecutor.Instance.AddTask(layoutTask);
    }

    private void ApplyGraphPositions()
    {
        float width = 100;
        float height = 100;

        foreach (var graphNode in graphNodes)
        {
            graphNode.SetPositionFromGraph(ref width, ref height);
        }

        // Make sure this control is big enough to contain all the child nodes and to make the scroll container work
        CustomMinimumSize = new Vector2((int)Math.Ceiling(width), (int)Math.Ceiling(height)) + Margin;
    }

    private void CenterOnGraph()
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || GetParent() is not DraggableScrollContainer scroll)
            return;

        var centre = CalculateAverageNodePosition() - scroll.Size * 0.5f;
        scroll.ScrollHorizontal = (int)centre.X;
        scroll.ScrollVertical = (int)centre.Y;
    }

    private void CreateLines()
    {
        lines.Clear();

        // Generate the line list
        foreach (var graphNode in graphNodes)
        {
            foreach (var (nodeLink, share, host) in graphNode.Links)
            {
                if (graphNode.CreatedControl == null || nodeLink.CreatedControl == null)
                {
                    GD.PrintErr("Invalid state of graph node (missing created Control)");
                    continue;
                }

                lines.Add((graphNode.CreatedControl, nodeLink.CreatedControl, share, host));
            }
        }

        // Queue a redrawing to draw all the connection lines again
        QueueRedraw();
    }

    private void GenerateGraphGraphics(RunResults autoEvoResults, Patch forPatch)
    {
        foreach (var graphNode in graphNodes)
        {
            if (graphNode.Result is not { } result)
            {
                var resource = resourceScene.Instantiate<FoodChainResource>();
                if (graphNode.Resource.Kind is FoodKind.Dissolved or FoodKind.Particulate)
                {
                    resource.ShowOrganicMatter(graphNode.Resource.Kind == FoodKind.Particulate);
                }
                else
                {
                    resource.ShowCompound(graphNode.Resource.Compound, graphNode.Resource.Kind == FoodKind.Chunk);
                }

                AddChild(resource);
                graphNode.CreatedControl = resource;
                continue;
            }

            var button = speciesResultButtonScene.Instantiate<SpeciesResultButton>();
            button.DisplaySpecies(result, false);
            result.OldPopulationInPatches.TryGetValue(forPatch, out var previous);
            double current = autoEvoResults.GetNewSpeciesPopulationInPatch(result, forPatch);
            button.DisplayPopulation(current, previous, true);
            button.HideGlobalPopulation();
            button.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            button.SetAnchorsPreset(LayoutPreset.TopLeft);
            button.Disabled = current <= 0;
            button.Connect(SpeciesResultButton.SignalName.SpeciesSelected,
                new Callable(this, nameof(OnSpeciesClicked)));
            var redraw = Callable.From(QueueRedraw);
            button.Connect(SignalName.MouseEntered, redraw);
            button.Connect(SignalName.MouseExited, redraw);
            button.Connect(SignalName.FocusEntered, redraw);
            button.Connect(SignalName.FocusExited, redraw);
            AddChild(button);
            button.Size = button.GetCombinedMinimumSize();
            graphNode.CreatedControl = button;
        }
    }

    private void OnSpeciesClicked(uint id)
    {
        EmitSignal(SignalName.SpeciesSelected, id);
    }

    private class GraphNode
    {
        public readonly RunResults.SpeciesResult? Result;
        public readonly FoodSource Resource;
        public readonly List<(GraphNode Provider, float Share, bool Host)> Links = new();

        public Control? CreatedControl;

        private Vector2 graphPosition;

        public GraphNode(RunResults.SpeciesResult result)
        {
            Result = result;
        }

        public GraphNode(FoodSource resource)
        {
            Resource = resource;
        }

        public Vector2 GetControlSize()
        {
            if (CreatedControl == null)
                throw new InvalidOperationException("No control created");

            return CreatedControl.Size;
        }

        public void ReportComputedGraphPosition(Vector2 position)
        {
#if DEBUG
            if (float.IsNaN(position.X) || float.IsNaN(position.Y))
            {
                GD.PrintErr("Graph node position is NaN");
                position = Vector2.Zero;
            }
#endif

            graphPosition = position;
        }

        public void SetPositionFromGraph(ref float maximumWidth, ref float maximumHeight)
        {
            if (CreatedControl == null)
                throw new InvalidOperationException("No control created");

            var halfSize = CreatedControl.Size * 0.5f;

            // Center on the graph point so that different-sized controls look good
            CreatedControl.Position = graphPosition - halfSize;

            float right = graphPosition.X + halfSize.X;
            float bottom = graphPosition.Y + halfSize.Y;

            if (right > maximumWidth)
                maximumWidth = right;

            if (bottom > maximumHeight)
                maximumHeight = bottom;
        }

        public override string ToString()
        {
            return Result?.Species.ToString() ?? Resource.ToString();
        }
    }
}
