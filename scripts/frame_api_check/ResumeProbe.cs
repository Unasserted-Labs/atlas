using Frame;

// The upstream CI probe understands the mounted reply but its parser expects
// a value on every subsequent message. Observe resume notifications separately.
sealed class ResumeProbe : IDesktopBackend, INativeWindow
{
    public bool Suspended { get; private set; }
    public bool Visible { get; private set; }
    public bool Focused { get; private set; }
    public string LastMessage { get; private set; } = "";
    public Features Features => Features.Windows | Features.DocumentMessages;
    private Uri? document;

    public int Run(Action started, bool background)
    {
        started();
        return 0;
    }

    public void Stop() { }
    public bool Post(Action action) => false;
    public INativeWindow Create(WindowOptions options)
    {
        document = options.Source;
        return this;
    }

    public event Func<Uri, bool>? Navigating;
    public event Action<Uri>? Loading;
    public event Action<Uri>? Loaded;
    public event Action? Closed;
    public event Action<Uri>? Popup { add { } remove { } }
    public event Action<Uri, string>? Message { add { } remove { } }

    public void Show()
    {
        if (document is null || Navigating?.Invoke(document) != true)
            throw new InvalidOperationException("Window failed to open");
        Visible = true;
        Loading?.Invoke(document);
        Loaded?.Invoke(document);
    }

    public void Hide() => Visible = false;
    public void Suspend() => Suspended = true;
    public void Resume() => Suspended = false;
    public void Focus() => Focused = Visible = true;
    public void Close() => Closed?.Invoke();
    public void Minimize() { }
    public void Resize(int width, int height) { }
    public void Send(string message) => LastMessage = message;
}
