using System.Linq;
using Xunit;

namespace AutoDispatch.Tests;

/// <summary>
/// Verifies that AutoDispatch.Generator discovers [Handler]/[NotificationHandler]/[StreamHandler]
/// classes declared in a *referenced assembly* (e.g. a separate "Contracts"/"Handlers" project in a
/// Clean Architecture layout), not just classes in the current compilation's syntax trees. This is
/// the cross-assembly parity feature matching MediatR's <c>RegisterServicesFromAssemblies</c>.
/// </summary>
public class CrossAssemblyHandlerDiscoveryTests
{
    [Fact]
    public void Handler_DeclaredInReferencedAssembly_IsDiscoveredAndDispatched()
    {
        var contractsRef = DispatchGeneratorTests.BuildReferencedAssembly(@"
using AutoDispatch;

public sealed class CreateOrderCommand { }

[Handler]
public sealed class CreateOrderHandler
{
    public int Handle(CreateOrderCommand cmd) => 42;
}", "Contracts_" + System.Guid.NewGuid().ToString("N"));

        // The consuming compilation declares no handlers of its own — every handler it dispatches
        // to comes exclusively from the referenced "Contracts" assembly.
        var result = DispatchGeneratorTests.RunGeneratorResult(@"
public sealed class Marker { }", new[] { contractsRef });

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));

        var dispatcherSrc = result.Sources["AutoDispatch.Dispatcher.g.cs"];
        Assert.Contains("Send(global::CreateOrderCommand command)", dispatcherSrc);
        Assert.Contains("Handle(command);", dispatcherSrc);
    }

    [Fact]
    public void NotificationHandler_DeclaredInReferencedAssembly_IsDiscovered()
    {
        var contractsRef = DispatchGeneratorTests.BuildReferencedAssembly(@"
using AutoDispatch;

public sealed class OrderCreatedNotification { }

[NotificationHandler]
public sealed class OrderCreatedAuditHandler
{
    public System.Threading.Tasks.Task HandleAsync(OrderCreatedNotification notification) => System.Threading.Tasks.Task.CompletedTask;
}", "Contracts_" + System.Guid.NewGuid().ToString("N"));

        var result = DispatchGeneratorTests.RunGeneratorResult(@"
public sealed class Marker { }", new[] { contractsRef });

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));

        var dispatcherSrc = result.Sources["AutoDispatch.Dispatcher.g.cs"];
        Assert.Contains("OrderCreatedAuditHandler", dispatcherSrc);
        Assert.Contains("global::OrderCreatedNotification", dispatcherSrc);
    }

    [Fact]
    public void StreamHandler_DeclaredInReferencedAssembly_IsDiscovered()
    {
        var contractsRef = DispatchGeneratorTests.BuildReferencedAssembly(@"
using AutoDispatch;
using System.Collections.Generic;
using System.Threading;

public sealed class GetOrdersQuery { }

[StreamHandler]
public sealed class GetOrdersStreamHandler
{
    public async IAsyncEnumerable<int> HandleAsync(GetOrdersQuery query, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        yield return 1;
        await System.Threading.Tasks.Task.CompletedTask;
    }
}", "Contracts_" + System.Guid.NewGuid().ToString("N"));

        var result = DispatchGeneratorTests.RunGeneratorResult(@"
public sealed class Marker { }", new[] { contractsRef });

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));

        var dispatcherSrc = result.Sources["AutoDispatch.Dispatcher.g.cs"];
        Assert.Contains("GetOrdersStreamHandler", dispatcherSrc);
        Assert.Contains("global::GetOrdersQuery", dispatcherSrc);
    }

    [Fact]
    public void Handler_DeclaredInReferencedAssembly_IsRegisteredInServiceCollection()
    {
        var contractsRef = DispatchGeneratorTests.BuildReferencedAssembly(@"
using AutoDispatch;

public sealed class PingCommand { }

[Handler]
public sealed class PingHandler
{
    public void Handle(PingCommand cmd) { }
}", "Contracts_" + System.Guid.NewGuid().ToString("N"));

        var result = DispatchGeneratorTests.RunGeneratorResult(@"
public sealed class Marker { }", new[] { contractsRef });

        Assert.Empty(result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));

        var registrationSrc = result.Sources["AutoDispatch.Registration.g.cs"];
        Assert.Contains("services.AddScoped<global::PingHandler>();", registrationSrc);
    }
}
