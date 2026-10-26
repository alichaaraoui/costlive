using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CostLive.Connector.Revit.Logging;

namespace CostLive.Connector.Revit.Commands;

/// <summary>Disconnect: stop the flusher and close the hub connection (spec 06 §3).</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class DisconnectCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            var app = App.Current;
            if (app?.Session is not { } session)
            {
                TaskDialog.Show("CostLive", "Not connected.");
                return Result.Cancelled;
            }

            app.EndSession(session);
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "Disconnect failed");
            message = ex.Message;
            return Result.Failed;
        }
    }
}
