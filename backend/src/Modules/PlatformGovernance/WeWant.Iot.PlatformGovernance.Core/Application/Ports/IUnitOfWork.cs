namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 工作单元端口：一次提交内的业务写入与审计写入同事务落库。
/// </summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
