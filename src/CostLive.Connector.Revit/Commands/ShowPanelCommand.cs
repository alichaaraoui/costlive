using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CostLive.Connector.Revit.Logging;

namespace CostLive.Connector.Revit.Commands;

/// <summary>Show Panel: show the docked dashboard pane.</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class ShowPanelCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            commandData.Application.GetDockablePane(App.PaneId).Show();
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "Show Panel failed");
            message = ex.Message;
            return Result.Failed;
        }
    }
}
