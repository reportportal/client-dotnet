using ReportPortal.Client.Abstractions.Resources;

namespace ReportPortal.Client.Abstractions
{
    /// <summary>
    /// A client service that also provides general service information.
    /// </summary>
    /// <remarks>
    /// Kept as a separate interface to not break existing <see cref="IClientService"/> implementations.
    /// Consumers must check whether a service implements it, and wrappers/decorators of <see cref="IClientService"/>
    /// should implement it too and forward <see cref="ServiceInfo"/>, otherwise the information is treated as unavailable.
    /// </remarks>
    public interface IClientServiceWithServiceInfo : IClientService
    {
        /// <summary>
        /// Gets the resource for retrieving general service information.
        /// </summary>
        IServiceInfoResource ServiceInfo { get; }
    }
}
