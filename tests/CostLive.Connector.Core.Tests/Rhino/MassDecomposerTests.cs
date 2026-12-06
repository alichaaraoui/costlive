using CostLive.Connector.Core.Rhino;
using CostLive.Contracts;

namespace CostLive.Connector.Core.Tests.Rhino;

public sealed class MassDecomposerTests
{
    private const string Id = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";

    /// <summary>A w × d × h box from z = 0: section is w × d inside, its six faces with their normals.</summary>
    private static MassGeometry Box(double w, double d, double h) => new(
        0, h,
        z => z >= 0 && z <= h ? w * d : 0,
        [
            new(w * d, 1), new(w * d, -1), // top, bottom
            new(w * h, 0), new(w * h, 0), new(d * h, 0), new(d * h, 0),
        ],
        w * d * h);

    /// <summary>R2: an L-shaped extrusion (two arms, 100 × 40 and 40 × 60 sharing a 40 × 40 corner), h high.</summary>
    private static MassGeometry LShape(double h)
    {
        // Plan polygon (0,0) (100,0) (100,40) (40,40) (40,100) (0,100): area 100×40 + 40×60 = 6,400; perimeter 400.
        (double X, double Y)[] plan = [(0, 0), (100, 0), (100, 40), (40, 40), (40, 100), (0, 100)];
        var area = ShoelaceArea(plan);
        var faces = new List<MassFace> { new(area, 1), new(area, -1) };
        for (var i = 0; i < plan.Length; i++)
        {
            var (a, b) = (plan[i], plan[(i + 1) % plan.Length]);
            faces.Add(new MassFace(Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2)) * h, 0));
        }
        return new MassGeometry(0, h, z => z >= 0 && z <= h ? area : 0, faces, area * h);
    }

    private static double ShoelaceArea((double X, double Y)[] p)
    {
        var sum = 0.0;
        for (var i = 0; i < p.Length; i++)
        {
            var (a, b) = (p[i], p[(i + 1) % p.Length]);
            sum += a.X * b.Y - b.X * a.Y;
        }
        return Math.Abs(sum) / 2;
    }

    private static ElementDto Find(MassDecomposition d, string key) => d.All.Single(e => e.Key == key);

    [Fact]
    public void R1_box_100_by_60_by_39()
    {
        var d = MassDecomposer.Decompose(Id, "Tower", "Massing", Box(100, 60, 39), new MassSettings(13, 0.40));

        var floors = d.Derived.Where(e => e.Category == Categories.Floors).ToList();
        Assert.Equal(3, floors.Count);
        Assert.All(floors, f => Assert.Equal(6_000, f.Q.AreaSf, 9));
        Assert.Equal(["Level 1", "Level 2", "Level 3"], floors.Select(f => f.Level));
        Assert.Equal([$"{Id}#floor-0", $"{Id}#floor-1", $"{Id}#floor-2"], floors.Select(f => f.Key));
        Assert.All(floors, f => Assert.Equal(MassDecomposer.SlabType, f.TypeName));

        Assert.Equal(18_000, d.Mass.Q.AreaSf, 9);
        Assert.Equal(234_000, d.Mass.Q.VolumeCf, 9);
        Assert.Equal(Categories.Mass, d.Mass.Category);
        Assert.Equal("Tower", d.Mass.TypeName);
        Assert.Equal(StableId.From(Id), d.Mass.ElementId);

        var facade = Find(d, $"{Id}#facade");
        Assert.Equal(Categories.Walls, facade.Category);
        Assert.Equal(MassDecomposer.FacadeType, facade.TypeName);
        Assert.Equal("Exterior", facade.Params![ParamKeys.Function]);
        Assert.Equal(7_488, facade.Q.AreaSf, 9);

        var glazing = Find(d, $"{Id}#glazing");
        Assert.Equal(Categories.CurtainWallPanels, glazing.Category);
        Assert.Equal(MassDecomposer.GlazingType, glazing.TypeName);
        Assert.Equal(4_992, glazing.Q.AreaSf, 9);

        var roof = Find(d, $"{Id}#roof");
        Assert.Equal(Categories.Roofs, roof.Category);
        Assert.Equal(MassDecomposer.RoofType, roof.TypeName);
        Assert.Equal(6_000, roof.Q.AreaSf, 9);

        Assert.All(d.Derived, e => Assert.Equal(StableId.From(e.Key), e.ElementId));
        Assert.Equal(7, d.All.Count);
    }

    [Fact]
    public void R1_mass_params_in_invariant_culture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
            var d = MassDecomposer.Decompose(Id, "Tower", "Massing", Box(100, 60, 39), new MassSettings(13.5, 0.35, "Office"),
                new Dictionary<string, string> { [ParamKeys.Material] = "Concrete" });

            Assert.Equal("13.5", d.Mass.Params![ParamKeys.FloorToFloorFt]);
            Assert.Equal("0.35", d.Mass.Params[ParamKeys.GlazingRatio]);
            Assert.Equal("Office", d.Mass.Params[ParamKeys.BuildingType]);
            Assert.Equal("Concrete", d.Mass.Params[ParamKeys.Material]);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Fact]
    public void R2_L_shape_30_ft_high_has_floors_at_0_and_13_only()
    {
        var heights = new List<double>();
        var geometry = LShape(30);
        var probe = geometry with { SectionAreaSfAt = z => { heights.Add(z); return geometry.SectionAreaSfAt(z); } };

        var d = MassDecomposer.Decompose(Id, "L", "Massing", probe);

        var floors = d.Derived.Where(e => e.Category == Categories.Floors).ToList();
        Assert.Equal(2, floors.Count);
        Assert.Equal([$"{Id}#floor-0", $"{Id}#floor-1"], floors.Select(f => f.Key));
        Assert.Equal(2, heights.Count);
        Assert.Equal(0, heights[0], 1);
        Assert.Equal(13, heights[1], 1);
        Assert.Equal(12_800, d.Mass.Q.AreaSf, 9); // 2 × 6,400
        // Perimeter 400 × 30 = 12,000 SF vertical at the default 0.40 glazing.
        Assert.Equal(7_200, Find(d, $"{Id}#facade").Q.AreaSf, 9);
        Assert.Equal(4_800, Find(d, $"{Id}#glazing").Q.AreaSf, 9);
    }

    [Theory]
    [InlineData(39, 13, 3)]
    [InlineData(30, 13, 2)]
    [InlineData(38.999, 13, 2)]
    [InlineData(10, 13, 1)] // a one-storey pavilion still has a floor
    [InlineData(0, 13, 0)]
    public void Floor_count(double height, double f2f, int expected) =>
        Assert.Equal(expected, MassDecomposer.FloorCount(height, f2f));

    [Fact]
    public void Faces_split_by_normal()
    {
        MassFace[] faces =
        [
            new(100, 0.29), new(100, -0.29), // vertical
            new(50, 0.5),                    // sloped: neither facade nor roof
            new(40, 0.71),                   // roof
            new(30, -1),                     // underside
        ];
        var g = new MassGeometry(0, 13, _ => 100, faces, 1300);

        var d = MassDecomposer.Decompose(Id, "M", "Massing", g, new MassSettings(GlazingRatio: 0.5));

        Assert.Equal(100, Find(d, $"{Id}#facade").Q.AreaSf, 9);
        Assert.Equal(100, Find(d, $"{Id}#glazing").Q.AreaSf, 9);
        Assert.Equal(40, Find(d, $"{Id}#roof").Q.AreaSf, 9);
    }

    [Fact]
    public void Zero_glazing_leaves_out_the_glazing_element()
    {
        var d = MassDecomposer.Decompose(Id, "M", "Massing", Box(100, 60, 39), new MassSettings(GlazingRatio: 0));
        Assert.DoesNotContain(d.All, e => e.Key == MassDecomposer.GlazingKey(Id));
        Assert.Equal(12_480, Find(d, $"{Id}#facade").Q.AreaSf, 9);
    }

    [Fact]
    public void Settings_from_user_text_with_defaults()
    {
        var facts = new ObjectFacts(
            [new LayerFacts("Massing", UserText: new Dictionary<string, string> { [UserTextKeys.FloorToFloorFt] = "14.5" })],
            new Dictionary<string, string> { [UserTextKeys.GlazingRatio] = "0.6", [UserTextKeys.BuildingType] = "Office" },
            IsClosedSolid: true);
        Assert.Equal(new MassSettings(14.5, 0.6, "Office"), MassSettings.From(facts));

        var bad = new ObjectFacts([new LayerFacts("Massing")],
            new Dictionary<string, string> { [UserTextKeys.FloorToFloorFt] = "-3", [UserTextKeys.GlazingRatio] = "40" });
        Assert.Equal(MassSettings.Default, MassSettings.From(bad));
    }

    [Fact]
    public void Removed_keys_when_a_mass_loses_a_floor()
    {
        var before = MassDecomposer.Decompose(Id, "M", "Massing", Box(100, 60, 39));
        var after = MassDecomposer.Decompose(Id, "M", "Massing", Box(100, 60, 30));

        var removed = MassDecomposer.RemovedKeys(before.DerivedKeys, after.DerivedKeys);

        Assert.Equal([$"{Id}#floor-2"], removed);
        Assert.Empty(MassDecomposer.RemovedKeys(after.DerivedKeys, before.DerivedKeys));
    }

    [Fact]
    public void Mass_key_of_derived_keys()
    {
        Assert.Equal(Id, MassDecomposer.MassKeyOf(MassDecomposer.FloorKey(Id, 4)));
        Assert.Equal(Id, MassDecomposer.MassKeyOf(MassDecomposer.RoofKey(Id)));
        Assert.Equal(Id, MassDecomposer.MassKeyOf(Id));
    }

    [Fact]
    public void R3_slab_inside_a_mass_is_flagged_as_possible_double_count()
    {
        var mass = new BoundedElement("mass-1", Categories.Mass, new Bounds(0, 0, 0, 100, 60, 39));
        var inside = new BoundedElement("slab-in", Categories.Floors, new Bounds(10, 10, 13, 90, 50, 14));
        var outside = new BoundedElement("slab-out", Categories.Floors, new Bounds(200, 0, 0, 300, 60, 1));
        var derived = new BoundedElement("mass-1#floor-1", Categories.Floors, new Bounds(0, 0, 13, 100, 60, 13));
        var wall = new BoundedElement("wall", Categories.Walls, new Bounds(10, 10, 0, 11, 50, 13));

        var found = MassDecomposer.FindPossibleDoubleCounts([mass, inside, outside, derived, wall]);

        var hit = Assert.Single(found);
        Assert.Equal(new PossibleDoubleCount("slab-in", "mass-1"), hit);
        Assert.Equal("possible double count", hit.Message);
    }

    [Fact]
    public void R3_both_still_count()
    {
        // The mass gives 18,000 SF of derived floors; a separate Floors-layer slab is classified and sent on its own.
        var d = MassDecomposer.Decompose(Id, "Tower", "Massing", Box(100, 60, 39));
        var slab = new Classifier().Classify(new ObjectFacts([new LayerFacts("Floors")], IsClosedSolid: true))!;

        Assert.Equal(18_000, d.Derived.Where(e => e.Category == Categories.Floors).Sum(e => e.Q.AreaSf), 9);
        Assert.Equal(Categories.Floors, slab.Category);
    }
}
