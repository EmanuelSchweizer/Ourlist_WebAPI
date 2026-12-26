using Microsoft.AspNetCore.SignalR;
using ShoppingList_WebAPI.Hubs;

namespace ShoppingList_WebAPI.Tests.TestHelpers;

public record SentMessage(string Group, string Method, object? Payload);

/// <summary>
/// Records the messages sent to SignalR groups. Other targets are not supported.
/// </summary>
public class FakeHubContext : IHubContext<ShoppingListHub>, IHubClients
{
    private readonly List<SentMessage> _messages = new();

    public IReadOnlyList<SentMessage> Messages => _messages;

    IHubClients IHubContext<ShoppingListHub>.Clients => this;
    public IGroupManager Groups => throw new NotSupportedException();

    public IClientProxy Group(string groupName) => new GroupProxy(groupName, _messages);

    public IClientProxy All => throw new NotSupportedException();
    public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
    public IClientProxy Client(string connectionId) => throw new NotSupportedException();
    IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> connectionIds) => throw new NotSupportedException();
    public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) =>
        throw new NotSupportedException();
    IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> groupNames) =>
        throw new NotSupportedException();
    public IClientProxy User(string userId) => throw new NotSupportedException();
    public IClientProxy Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();

    private class GroupProxy(string group, List<SentMessage> messages) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            messages.Add(new SentMessage(group, method, args.SingleOrDefault()));
            return Task.CompletedTask;
        }
    }
}
