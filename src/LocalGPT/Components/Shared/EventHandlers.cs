using Microsoft.AspNetCore.Components;

namespace LocalGPT.Components.Shared;

/// <summary>Routes same-page setup links to the active Install render island.</summary>
[EventHandler("oninstallfragment", typeof(InstallFragmentEventArgs))]
public sealed class EventHandlers { }

/// <summary>Contains only a setup panel identifier from the browser fragment.</summary>
public sealed class InstallFragmentEventArgs : EventArgs
{
    /// <summary>Gets or sets the requested setup panel.</summary>
    public string? Section { get; set; }
}
