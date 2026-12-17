namespace WeWant.Iot.Host.Tests;

internal sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    private DateTimeOffset current = utcNow;

    public override DateTimeOffset GetUtcNow() => this.current;

    public void Advance(TimeSpan delta) => this.current = this.current.Add(delta);
}
