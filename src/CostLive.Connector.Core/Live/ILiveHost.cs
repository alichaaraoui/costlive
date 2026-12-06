using CostLive.Contracts;

namespace CostLive.Connector.Core.Live;

/// <summary>
/// What the shared <see cref="LiveSession"/> needs from a design tool (Revit, Rhino). Only <see cref="Post"/> may be
/// called from any thread; every other member is called inside an action passed to <see cref="Post"/>, i.e. on the
/// host's API thread (Revit: ExternalEvent; Rhino: <c>RhinoApp.InvokeOnUiThread</c>).
/// </summary>
public interface ILiveHost
{
    /// <summary>Queues <paramref name="action"/> on the host's API thread. Any thread; never blocks.</summary>
    void Post(Action action);

    /// <summary>
    /// Extracts every element of the tracked document and resets the change tracker's cache to it.
    /// Returns null when the document is gone (closed, invalid). Host thread.
    /// </summary>
    IReadOnlyList<ElementDto>? ExtractSnapshot();

    /// <summary>Selects and shows the given element ids (already de-duplicated and capped). Host thread.</summary>
    void Select(IReadOnlyList<long> elementIds);

    /// <summary>Shows a cost heatmap (spec 06 §12, spec 11 §8). Host thread.</summary>
    void ApplyHeatmap(HeatmapDto heatmap);

    /// <summary>Removes the heatmap. Host thread.</summary>
    void ClearHeatmap();

    /// <summary>The server refused this connector (schema or token): tell the user and end the session. Host thread.</summary>
    void OnRejected(string message);
}
