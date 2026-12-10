using CymaticLabs.InfluxDB.Data;

namespace InfluxDBAvaloniaStudio.Desktop.Services.Administration;

public sealed class PendingAdminMutation : IDisposable
{
    internal object Owner { get; }
    internal int Version { get; }
    internal InfluxCapability Capability { get; }
    internal Func<Task>? Execute { get; private set; }
    internal string[] Secrets { get; private set; }
    internal bool Used { get; set; }
    public string ActionKey { get; }
    public string Context { get; }
    public string Target { get; }
    public string Changes { get; }
    internal PendingAdminMutation(object owner, int version, InfluxCapability capability, string actionKey, string context, string target, string changes, Func<Task> execute, params string[] secrets)
    { Owner = owner; Version = version; Capability = capability; ActionKey = actionKey; Context = context; Target = target; Changes = changes; Execute = execute; Secrets = secrets; }
    public void Dispose() { Execute = null; Secrets = []; Used = true; }
}
