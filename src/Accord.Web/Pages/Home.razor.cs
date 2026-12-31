using System.Net;
using System.Text.Json;
using Accord.Shared;
using Accord.Web.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Accord.Web.Pages;

public partial class Home
{
    [Inject] private DemoApiService Sessions { get; set; } = default!;
    [CascadingParameter] private Action<DemoSession?>? SetSession { get; set; }

    private List<DemoPersona> _personas = [];
    private string _selectedPersona = "";
    private DemoSession? _session;
    private string? _error;
    private bool _loading = true;
    private bool _busy;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var personas = await Sessions.GetPersonasAsync();
            if (!personas.IsSuccess || personas.Value is null)
            {
                _error = personas.Detail ?? "Unable to load impersonation personas.";
                return;
            }
            _personas = personas.Value;
            _selectedPersona = _personas.FirstOrDefault()?.Id ?? "";
            var session = await Sessions.GetSessionAsync();
            if (session.IsSuccess) _session = session.Value;
            else if (session.StatusCode != HttpStatusCode.Unauthorized)
                _error = session.Detail ?? "Unable to load the session.";
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            _error = "Unable to connect to Accord. Check the server and try again.";
        }
        finally { _loading = false; SetSession?.Invoke(_session); }
    }

    private async Task SignInAsync()
    {
        if (_busy) return;
        _busy = true;
        _error = null;
        try
        {
            var response = await Sessions.SignInAsync(_selectedPersona);
            if (response.IsSuccess && response.Value is not null)
            {
                _session = response.Value;
                SetSession?.Invoke(_session);
            }
            else _error = response.Detail ?? "Unable to sign in as the selected persona.";
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        { _error = "Unable to connect to Accord. Try again."; }
        finally { _busy = false; }
    }

    private async Task SignOutAsync()
    {
        if (_busy) return;
        _busy = true;
        _error = null;
        try
        {
            var response = await Sessions.SignOutAsync();
            if (response.IsSuccess)
            {
                _session = null;
                SetSession?.Invoke(null);
            }
            else _error = response.Detail ?? "Unable to sign out.";
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        { _error = "Unable to connect to Accord. Try again."; }
        finally { _busy = false; }
    }
}
