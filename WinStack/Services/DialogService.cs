using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace WinStack.Services;

public sealed class DialogService(IJSRuntime js)
{
    public async Task OpenAsync<TDialog>(ElementReference opener) where TDialog : IComponent
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./js/dialogs.js");
        await module.InvokeVoidAsync("open", typeof(TDialog).Name, opener);
    }

    public async Task CloseAsync<TDialog>() where TDialog : IComponent
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./js/dialogs.js");
        await module.InvokeVoidAsync("close", typeof(TDialog).Name);
    }
}
