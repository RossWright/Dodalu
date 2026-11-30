namespace RossWright.MetalOculus.Avalonia;

public sealed class MetalOculusPaneCloseRequestedEventArgs : EventArgs
{
    public MetalOculusPaneCloseRequestedEventArgs(bool closeFloatingWindow)
    {
        CloseFloatingWindow = closeFloatingWindow;
    }

    public bool CloseFloatingWindow { get; }
}
