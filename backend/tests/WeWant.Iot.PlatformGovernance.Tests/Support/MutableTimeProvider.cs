namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    private DateTimeOffset current = utcNow;

    public override DateTimeOffset GetUtcNow() => this.current;

    public void Advance(TimeSpan delta) => this.current = this.current.Add(delta);

    public void Set(DateTimeOffset value) => this.current = value;
}
