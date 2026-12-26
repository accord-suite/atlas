using Accord.Shared;

namespace Accord.Api;

public sealed class DemoState
{
    private readonly Lock _lock = new();
    private bool _outageActive;

    public DemoStatus GetStatus()
    {
        lock (_lock)
        {
            return CreateStatus();
        }
    }

    public DemoStatus SetOutage(bool active)
    {
        lock (_lock)
        {
            _outageActive = active;
            return CreateStatus();
        }
    }

    private DemoStatus CreateStatus()
    {
        var direct = _outageActive ? "Outage" : "Healthy";
        return new DemoStatus(_outageActive,
        [
            new DemoService("Demo database", "TechComponent", direct, direct),
            new DemoService("Student portal", "UserApplication", "Healthy", direct),
            new DemoService("Course catalogue", "UserApplication", "Healthy", _outageActive ? "Degraded" : "Healthy"),
            new DemoService("Student services", "BusinessService", "Healthy", direct)
        ]);
    }
}
