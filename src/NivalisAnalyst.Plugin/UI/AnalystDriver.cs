using UnityEngine;

namespace NivalisAnalyst.Plugin.UI;

/// <summary>
/// Minimal MonoBehaviour registered in the IL2CPP domain.
/// Forwards Unity lifecycle callbacks to the pure managed AnalystPanelController
/// so Il2CppInterop never has to inspect .NET-only fields like ConcurrentQueue or HttpClient.
/// </summary>
public sealed class AnalystDriver : MonoBehaviour
{
    public AnalystDriver(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        AnalystPanelController.Instance?.Tick();
    }

    private void OnDestroy()
    {
        AnalystPanelController.Instance?.Dispose();
    }
}
