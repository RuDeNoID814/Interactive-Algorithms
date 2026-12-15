using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AlgoLab.Labs.Lab5.Graphs;

public sealed class GraphPointer(
    Func<GraphPoint, Task> place,
    Func<int, GraphPoint, Task> move,
    Func<int, GraphPoint?, Task> preview) : IAsyncDisposable
{
    private DotNetObjectReference<GraphPointer>? _reference;
    private IJSObjectReference? _connection;
    private bool _disposed;

    public async Task ConnectAsync(IJSRuntime js, ElementReference canvas)
    {
        if (_disposed)
            return;
        _reference = DotNetObjectReference.Create(this);
        var connection = await js.InvokeAsync<IJSObjectReference>("algoLabGraph.connect", canvas, _reference);
        if (_disposed)
            await DisconnectAsync(connection);
        else
            _connection = connection;
    }

    [JSInvokable]
    public Task PointerAction(string action, int id, int x, int y)
    {
        if (_disposed)
            return Task.CompletedTask;
        var point = GraphDocument.ClampPoint(x, y);
        return action switch
        {
            "place" => place(point),
            "move" => move(id, point),
            "preview" => preview(id, point),
            "cancel" => preview(id, null),
            _ => Task.CompletedTask
        };
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        if (_connection is not null)
            await DisconnectAsync(_connection);
        _reference?.Dispose();
    }

    private static async ValueTask DisconnectAsync(IJSObjectReference connection)
    {
        await connection.InvokeVoidAsync("dispose");
        await connection.DisposeAsync();
    }
}
