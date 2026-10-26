using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CostLive.Connector.Revit.Logging;

namespace CostLive.Connector.Revit.Commands;

/// <summary>Connect: snapshot the active project document and start streaming (spec 06 §3).</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class ConnectCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            var app = App.Current;
            if (app is null)
            {
                message = "CostLive did not start correctly. See the log in %AppData%\\CostLive\\logs.";
                return Result.Failed;
            }

            var doc = commandData.Application.ActiveUIDocument?.Document;
            if (doc is null)
            {
                TaskDialog.Show("CostLive", "Open a project first.");
                return Result.Cancelled;
            }
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show("CostLive", "Family documents can't be connected. Open a project model.");
                return Result.Cancelled;
            }
            if (doc.IsLinked)
            {
                TaskDialog.Show("CostLive", "Linked models are out of scope. Open the host model.");
                return Result.Cancelled;
            }

            if (app.Session is { IsStopped: false } current)
            {
                if (current.Tracks(doc))
                {
                    TaskDialog.Show("CostLive", $"'{current.ModelTitle}' is already connected. Use Resync to send it again.");
                    return Result.Cancelled;
                }
                FileLog.Info($"Switching tracked document from '{current.ModelTitle}' to '{doc.Title}'");
            }

            var session = app.BeginSession(commandData.Application, doc);
            FileLog.Info($"Connect: tracking '{session.ModelTitle}' → {app.Config.ServerUrl}");
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            FileLog.Error(ex, "Connect failed");
            message = ex.Message;
            return Result.Failed;
        }
    }
}
