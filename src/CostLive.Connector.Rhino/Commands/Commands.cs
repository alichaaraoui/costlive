using CostLive.Connector.Core.Rhino;
using CostLive.Connector.Rhino.Live;
using CostLive.Connector.Rhino.UI;
using CostLive.Contracts;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Input;
using Rhino.Input.Custom;

namespace CostLive.Connector.Rhino.Commands;

/// <summary>Connect the active document to CostLive (spec 11 §7).</summary>
public sealed class CostLiveConnect : Command
{
    public override string EnglishName => "CostLiveConnect";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode) =>
        Connection.Connect(doc) ? Result.Success : Result.Failure;
}

/// <summary>Stop sending changes.</summary>
public sealed class CostLiveDisconnect : Command
{
    public override string EnglishName => "CostLiveDisconnect";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Connection.Disconnect("CostLiveDisconnect");
        return Result.Success;
    }
}

/// <summary>Send every object again (a fresh snapshot replaces what the server has).</summary>
public sealed class CostLiveResync : Command
{
    public override string EnglishName => "CostLiveResync";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Connection.Resync();
        return Result.Success;
    }
}

/// <summary>Open the CostLive panel with the dashboard.</summary>
public sealed class CostLivePanel : Command
{
    public override string EnglishName => "CostLivePanel";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        global::Rhino.UI.Panels.OpenPanel(CostPanel.PanelId);
        RhinoApp.WriteLine($"CostLive: {Connection.Status()}");
        return Result.Success;
    }
}

/// <summary>
/// Classify selected objects by hand (spec 11 §4): writes object user text <c>costlive.category</c> and optionally
/// <c>costlive.type</c>. The "fix the unclassified ones" tool.
/// </summary>
public sealed class CostLiveClassify : Command
{
    private static readonly (string Option, string Category)[] Choices =
    [
        ("Wall", Categories.Walls), ("Floor", Categories.Floors), ("Roof", Categories.Roofs), ("Ceiling", Categories.Ceilings),
        ("Glazing", Categories.CurtainWallPanels), ("Column", Categories.StructuralColumns), ("Beam", Categories.StructuralFraming),
        ("Foundation", Categories.StructuralFoundation), ("Stair", Categories.Stairs), ("Railing", Categories.Railings),
        ("Door", Categories.Doors), ("Window", Categories.Windows), ("Mass", Categories.Mass), ("Generic", Categories.GenericModel),
        ("Clear", ""),
    ];

    public override string EnglishName => "CostLiveClassify";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var rc = RhinoGet.GetMultipleObjects("Select objects to classify", false,
            ObjectType.Brep | ObjectType.Extrusion | ObjectType.SubD | ObjectType.Mesh | ObjectType.InstanceReference | ObjectType.Surface,
            out var refs);
        if (rc != Result.Success || refs is null || refs.Length == 0) return rc;

        var get = new GetOption();
        get.SetCommandPrompt("Cost category");
        foreach (var (option, _) in Choices) get.AddOption(option);
        if (get.Get() != GetResult.Option) return Result.Cancel;
        var category = Choices[get.OptionIndex() - 1].Category;

        var type = "";
        if (category.Length > 0)
        {
            var result = RhinoGet.GetString("Type name (Enter to keep the layer name)", true, ref type);
            if (result != Result.Success && result != Result.Nothing) return result;
        }

        foreach (var r in refs)
        {
            var obj = r.Object();
            if (obj is null) continue;
            var attributes = obj.Attributes.Duplicate();
            attributes.SetUserString(UserTextKeys.Category, category.Length == 0 ? null : category);
            attributes.SetUserString(UserTextKeys.Type, string.IsNullOrWhiteSpace(type) ? null : type.Trim());
            doc.Objects.ModifyAttributes(obj, attributes, quiet: true);
        }
        doc.Views.Redraw();
        RhinoApp.WriteLine(category.Length == 0
            ? $"CostLive: cleared the category on {refs.Length} object(s)."
            : $"CostLive: {refs.Length} object(s) are now {category}{(string.IsNullOrWhiteSpace(type) ? "" : $" '{type.Trim()}'")}.");
        return Result.Success;
    }
}
