using Godot;
using SubTerra.Core.Tiles;

namespace SubTerra.Presentation;

/// <summary>
/// What the temple is made of and lit by: the paint on its rock and floors, its torches,
/// the lava under it, the dark in a passage nobody has opened. <see cref="BoardView"/>
/// knows where a tile goes; this knows what it looks like.
/// </summary>
public static class Temple
{
    private const string Props = "res://resources/models/props/";

    /// <summary>Where the walls are broken off when the vaults are lifted away
    /// (<c>CUT</c> in tools/blender/cave.py).</summary>
    public const float WallTop = 1.15f;

    /// <summary>How far down the lake lies.</summary>
    private const float LakeDepth = -5f;

    /// <summary>A torch hangs lower while the vaults are off, so that it still shows.</summary>
    private const float TorchFromAbove = 1f;

    private const float TorchFromInside = 1.4f;

    private static readonly Dictionary<string, Material> Materials = [];

    private static ShaderMaterial Shaded(string shader) =>
        new() { Shader = GD.Load<Shader>($"res://resources/shaders/{shader}.gdshader") };

    private static ShaderMaterial Stone(string dark, string light, float heat = 0f, float speckle = 0.5f)
    {
        var stone = Shaded("stone");
        stone.SetShaderParameter("dark", new Color(dark));
        stone.SetShaderParameter("light_", new Color(light));
        stone.SetShaderParameter("heat_strength", heat);
        stone.SetShaderParameter("speckle", speckle);
        return stone;
    }

    private static Material Once(string key, Func<Material> make) =>
        Materials.TryGetValue(key, out var made) ? made : Materials[key] = make();

    /// <summary>The mountain: cold slate, its cut tops darker than any floor.</summary>
    public static Material Rock => Once("Rock", () =>
    {
        var rock = Stone("2b2840", "756f8c", heat: 1.6f);
        rock.SetShaderParameter("top", new Color("3b334b"));
        rock.SetShaderParameter("top_from", WallTop - 0.16f);
        return rock;
    });

    /// <summary>Under the temple, where the lake lights it red.</summary>
    private static Material Cliff => Once("Cliff", () =>
    {
        var cliff = Stone("33263a", "6e5566", heat: 3f);
        cliff.SetShaderParameter("heat_between", new Vector2(-0.8f, -2.4f));
        return cliff;
    });

    /// <summary>Rock that has come down: paler, freshly broken.</summary>
    public static Material Rubble => Once("Rubble", () => Stone("6f6474", "b3a5a4"));

    private static Material Spikes => Once("Spikes", () => Miniature.PaintFor("Steel"));

    private static Material Molten => Once("Molten", () =>
    {
        var lava = Shaded("lava");
        lava.SetShaderParameter("scale", 1.5f);
        lava.SetShaderParameter("crust", 0.12f);
        lava.SetShaderParameter("energy", 1.5f);
        return lava;
    });

    /// <summary>The floor, by what the tile is: seen from above it is most of what there
    /// is to tell one from another.</summary>
    private static Material Floor(TileKind kind) => Once($"Floor_{kind}", () => kind switch
    {
        TileKind.Entrance => Stone("8f7757", "cfb58a"),
        TileKind.Journal => Stone("55706e", "9ab3a6"),
        TileKind.Ruins => Stone("74483c", "b9806a", speckle: 1f),
        TileKind.Guardian => Stone("4d3c6e", "8a72ab"),
        TileKind.Sanctuary => Stone("a08355", "e2c78f", speckle: 0.2f),
        TileKind.Lava => Stone("33272f", "6a525a", heat: 2f),
        TileKind.SpikeTrap or TileKind.DartTrap => Stone("5c5a66", "97929a"),
        _ => Stone("76675f", "b39c8a"),
    });

    /// <summary>Paints a tile, part by part, by the names its materials carry.</summary>
    public static void Dress(Node node, TileKind kind)
    {
        if (node is MeshInstance3D { Mesh: { } shape } mesh)
        {
            // The loose stones and spikes the scenes lay out one by one are .obj files.
            if (mesh.Name.ToString().StartsWith("Debris_"))
            {
                mesh.MaterialOverride = Rubble;
            }
            else if (mesh.Name.ToString().StartsWith("Spike_"))
            {
                mesh.MaterialOverride = Spikes;
            }

            for (var surface = 0; mesh.MaterialOverride is null && surface < shape.GetSurfaceCount(); surface++)
            {
                var part = shape.SurfaceGetMaterial(surface)?.ResourceName ?? "";
                mesh.SetSurfaceOverrideMaterial(surface, part switch
                {
                    "Rock" => mesh.Name == "Cliff" ? Cliff : Rock,
                    "Flag" => Floor(kind),
                    "Molten" => Molten,
                    _ => Miniature.PaintFor(part),
                });
            }
        }

        foreach (var child in node.GetChildren())
        {
            Dress(child, kind);
        }
    }

    /// <summary>Opens the walls a Demolition has brought down, north, east, south, west as
    /// they lie on the table.</summary>
    public static void KnockThrough(Node cave, bool[] walls)
    {
        if (!walls.Contains(true))
        {
            return;
        }

        var breached = new Vector4(walls[0] ? 1f : 0f, walls[1] ? 1f : 0f, walls[2] ? 1f : 0f, walls[3] ? 1f : 0f);

        foreach (var rock in cave.FindChildren("*", nameof(MeshInstance3D), owned: false).OfType<MeshInstance3D>())
        {
            rock.SetInstanceShaderParameter("breached", breached);
        }
    }

    // ── Fire ────────────────────────────────────────────────────────────────

    private static readonly QuadMesh FlameShape = new() { Size = new Vector2(0.62f, 1f), CenterOffset = new Vector3(0f, 0.46f, 0f) };

    /// <summary>A flame, about <paramref name="height"/> tall, burning up from its origin.</summary>
    public static MeshInstance3D Flame(float height, Color? tint = null)
    {
        var flame = new MeshInstance3D
        {
            Name = "Flame",
            Mesh = FlameShape,
            Scale = Vector3.One * height,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The shader turns the quad to the eye, out of the box it was modelled in.
            CustomAabb = new Aabb(Vector3.One * -1f, Vector3.One * 2f),
            MaterialOverride = Once($"Flame_{tint}", () =>
            {
                var fire = Shaded("flame");

                if (tint is { } colour)
                {
                    fire.SetShaderParameter("core", colour.Lerp(Colors.White, 0.75f));
                    fire.SetShaderParameter("body", colour.Lerp(Colors.White, 0.2f));
                    fire.SetShaderParameter("tip", colour.Darkened(0.35f));
                }

                return fire;
            }),
        };
        flame.SetInstanceShaderParameter("phase", GD.Randf());
        return flame;
    }

    /// <summary>The light a flame throws, never quite still.</summary>
    public static OmniLight3D Firelight(Color colour, float energy, float range) => new Flicker
    {
        Name = "Firelight",
        LightColor = colour,
        Steady = energy,
        LightEnergy = energy,
        OmniRange = range,
        OmniAttenuation = 1.1f,
        LightVolumetricFogEnergy = 1.4f,
        ShadowEnabled = App.Settings.Quality != App.Settings.QualityLevel.Low,
        ShadowBias = 0.04f,
        ShadowNormalBias = 1.2f,
        // Far off, a shadow a few pixels wide is not worth redrawing the cave six times.
        DistanceFadeEnabled = true,
        DistanceFadeBegin = 60f,
        DistanceFadeLength = 10f,
        DistanceFadeShadow = 11f,
    };

    private static readonly Dictionary<(Mesh, Vector3), float> Reach = [];

    /// <summary>How far the bare wall is from the middle of the tile, going
    /// <paramref name="toward"/> at a given height: it is rock, never quite where the plan
    /// says.</summary>
    private static float WallAt(Node3D cave, Vector3 toward, float height)
    {
        var part = cave.FindChildren("*", nameof(MeshInstance3D), owned: false).OfType<MeshInstance3D>()
            .First(m => m.Name == (height < WallTop - 0.1f ? "Walls" : "Vault"));
        var key = (part.Mesh, toward + Vector3.Up * height);

        if (!Reach.TryGetValue(key, out var reach))
        {
            var from = Vector3.Up * height;
            var hit = part.Mesh.GenerateTriangleMesh().IntersectSegment(from, from + toward * 2.2f);
            Reach[key] = reach = hit.Count > 0 ? (hit["position"].AsVector3() - from).Length() : 0.9f;
        }

        return reach;
    }

    /// <summary>
    /// Hangs a tile's torches: on its closed sides, or in the corners of a crossroads,
    /// which has none. Their flame takes the colour of what the tile is.
    /// </summary>
    public static void Light(Node3D tile, TileKind kind, IReadOnlyList<Vector3> shut)
    {
        var glow = Palette.TileGlow(kind);
        var cave = tile.GetNode<Node3D>("Cave");

        switch (kind)
        {
            case TileKind.Lava:
                // The floor is on fire; it needs no torch.
                AddLight(tile, new Vector3(0f, 0.55f, 0f), glow, 2.4f, 4.6f);
                return;

            case TileKind.Bridge:
                AddLight(tile, new Vector3(0f, -0.9f, 0f), Palette.LavaGlow, 4.5f, 4.8f);
                return;

            case TileKind.DartTrap:
                // Nobody has lit this one: what little there is comes from next door.
                AddLight(tile, new Vector3(0.3f, 1f, -0.3f), new Color("8fa3d8"), 1.3f, 3.4f);
                return;

            case TileKind.Entrance when shut.Count == 0:
                var fire = Miniature.Piece(Props + "campfire.glb");
                // In the corner the camp leaves free, out of the party's way.
                fire.Position = new Vector3(-0.6f, 0f, 0.6f);
                fire.Scale = Vector3.One * 0.85f;
                tile.AddChild(fire);
                var flame = Flame(0.5f);
                flame.Position = new Vector3(0f, 0.06f, 0f);
                fire.AddChild(flame);
                AddLight(fire, new Vector3(0f, 0.55f, 0f), glow, 2.6f, 5.2f);
                return;
        }

        var sides = shut.Count switch
        {
            0 => [new Vector3(1f, 0f, -1f).Normalized(), new Vector3(-1f, 0f, 1f).Normalized()],
            3 => [Vector3.Left, Vector3.Right],
            _ => shut.Where(side => side == Vector3.Left).DefaultIfEmpty(shut[0]).ToList(),
        };

        Color? tint = kind == TileKind.Guardian ? glow : null;

        foreach (var side in sides)
        {
            var torch = Miniature.Piece(Props + "torch.glb");
            torch.Name = "Torch";
            // Modelled with its back to -Z.
            torch.Basis = new Basis(Vector3.Up, Mathf.Atan2(-side.X, -side.Z));
            var hung = new Torch { Name = $"Torch_{side.X:0}_{side.Z:0}" };
            hung.FromAbove = side * (WallAt(cave, side, TorchFromAbove - 0.24f) - 0.14f) + Vector3.Up * TorchFromAbove;
            hung.FromInside = side * (WallAt(cave, side, TorchFromInside - 0.2f) - 0.14f) + Vector3.Up * TorchFromInside;
            hung.AddChild(torch);
            hung.AddChild(Flame(0.34f, tint));
            AddLight(hung, new Vector3(0f, 0.16f, 0f) - side * 0.1f, glow, (kind == TileKind.Guardian ? 5.5f : 3.6f) / Mathf.Sqrt(sides.Count), 4.4f);
            tile.AddChild(hung);
        }
    }

    private static void AddLight(Node3D to, Vector3 at, Color colour, float energy, float range)
    {
        var light = Firelight(colour, energy, range);
        light.Position = at;
        to.AddChild(light);
    }

    // ── The eruption ────────────────────────────────────────────────────────

    /// <summary>How long the lava takes to fill a tile.</summary>
    public const float FloodTime = 0.9f;

    /// <summary>Up to an Explorer's shins, well under the broken tops of the walls: the
    /// passages still read from above.</summary>
    private const float FloodLevel = 0.34f;

    /// <summary>The first of it, as it wells up in the middle of the floor.</summary>
    private static readonly Vector3 FloodFrom = new(0.15f, 0.08f, 0.15f);

    private const float FloodGlow = 3f;

    /// <summary>
    /// The lava standing in a tile the Volcano has taken. It has a thickness, so that an
    /// open passage shows a front rather than the edge of a sheet.
    /// </summary>
    /// <param name="shut">The tile's walled sides, in its own frame. The lava stops inside
    /// the rock there: the walls stand back at their foot, and it would show under them.</param>
    public static Node3D Flood(IReadOnlyList<Vector3> shut)
    {
        // A hair short of the tile where it runs on, so that two pools never share a face.
        float Reach(Vector3 side) => shut.Any(wall => wall.Dot(side) > 0.9f) ? 1.15f : BoardView.TileSize / 2f - 0.01f;

        var (west, east) = (-Reach(Vector3.Left), Reach(Vector3.Right));
        var (north, south) = (-Reach(Vector3.Forward), Reach(Vector3.Back));
        var flood = new Node3D { Name = "Flood" };

        // On the floor and no lower, or it would show under the outer walls. Held from its
        // foot, so that it can be grown out of the floor.
        var foot = new Node3D { Name = "Foot", Position = Vector3.Up * 0.01f };
        flood.AddChild(foot);
        foot.AddChild(new MeshInstance3D
        {
            Name = "Pool",
            Mesh = new BoxMesh { Size = new Vector3(east - west, FloodLevel, south - north) },
            Position = new Vector3((east + west) / 2f, FloodLevel / 2f, (south + north) / 2f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = Once("Flood", () =>
            {
                var lava = Shaded("lava");
                lava.SetShaderParameter("scale", 0.9f);
                lava.SetShaderParameter("crust", 0.3f);
                lava.SetShaderParameter("energy", 1.5f);
                lava.SetShaderParameter("flow", 0.12f);
                return lava;
            }),
        });
        // No shadow: a whole temple can go under, and it lights from everywhere at once.
        flood.AddChild(new OmniLight3D
        {
            Name = "Glow",
            Position = Vector3.Up,
            LightColor = Palette.LavaGlow,
            LightEnergy = FloodGlow,
            OmniRange = 4.5f,
        });
        return flood;
    }

    /// <summary>Wells a tile's lava up out of the floor, <paramref name="at"/> seconds from now.</summary>
    public static Tween Rise(Node3D flood, float at)
    {
        var glow = flood.GetNode<OmniLight3D>("Glow");
        var foot = flood.GetNode<Node3D>("Foot");
        foot.Scale = FloodFrom;
        flood.Visible = false;
        glow.LightEnergy = 0f;

        var tween = flood.CreateTween();
        tween.TweenInterval(at);
        tween.TweenCallback(Callable.From(() => flood.Visible = true));
        tween.TweenProperty(foot, "scale", Vector3.One, FloodTime)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(glow, "light_energy", FloodGlow, FloodTime * 0.5f);
        return tween;
    }

    // ── Around the temple ───────────────────────────────────────────────────

    /// <summary>The lake of lava the whole temple stands over, dying out into the dark.</summary>
    public static MeshInstance3D Lake() => new()
    {
        Name = "Lake",
        Mesh = new PlaneMesh { Size = Vector2.One * 260f },
        Position = new Vector3(0f, LakeDepth, 0f),
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        MaterialOverride = Once("Lake", () =>
        {
            var lava = Shaded("lava");
            lava.SetShaderParameter("scale", 0.3f);
            lava.SetShaderParameter("crust", 1f);
            lava.SetShaderParameter("energy", 0.55f);
            lava.SetShaderParameter("widest", 0.17f);
            lava.SetShaderParameter("white_hot", new Color("ff9a36"));
            lava.SetShaderParameter("hot", new Color("e0400f"));
            lava.SetShaderParameter("dies_at", 48f);
            return lava;
        }),
    };

    /// <summary>The dark in a passage that has not been opened, across the mouth a tile
    /// has on that <paramref name="side"/>.</summary>
    public static MeshInstance3D Unknown(Vector3 side) => new()
    {
        Name = "Unknown",
        Mesh = new QuadMesh { Size = new Vector2(2.2f, 2.5f) },
        Position = side * (BoardView.TileSize / 2f + 0.03f) + Vector3.Up * 1.15f,
        Basis = new Basis(Vector3.Up, Mathf.Atan2(side.X, side.Z)),
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        MaterialOverride = Once("Unknown", () => Shaded("unknown")),
    };
}
