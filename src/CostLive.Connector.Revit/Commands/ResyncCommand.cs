using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CostLive.Connector.Revit.Logging;

namespace CostLive.Connector.Revit.Commands;

/// <summary>Resync: send a full snapshot of the tracked document again (sequence restarts at 1).</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class ResyncCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            if (App.Current?.Session is not { IsStopped: false } session)
            {
                TaskDialog.Show("CostLive", "Not connected. Press Connect first.");
                return Result.Cancelled;
            }

            session.RequestResync();
            FileLog.Info("Resync requested by the user");
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "Resync failed");
            message = ex.Message;
            return Result.Failed;
        }
    }
}
