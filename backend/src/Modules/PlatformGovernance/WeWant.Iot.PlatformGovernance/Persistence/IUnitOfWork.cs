namespace WeWant.Iot.PlatformGovernance.Persistence;

/// <summary>
/// 工作单元：模块内部事务协作者，一次提交内的业务写入与审计写入同事务落库。
/// </summary>
internal interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
