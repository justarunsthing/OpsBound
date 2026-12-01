namespace OpsBound.Web;

public sealed class ResetDialog
{
    public event Action? OpenRequested;

    public void Open() => OpenRequested?.Invoke();
}
