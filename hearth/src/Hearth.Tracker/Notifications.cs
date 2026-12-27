#if WINDOWS10_0_19041_0_OR_GREATER
using System.Collections.Concurrent;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Hearth.Tracker;

// Counts notifications as they arrive in the Windows notification center, by app. Windows only lets
// packaged apps read them, after you allow it, so this does nothing in the plain .exe version.
internal sealed class NotificationCounter
{
    readonly HashSet<uint> _seen = [];
    readonly DateTimeOffset _started = DateTimeOffset.Now;
    readonly ConcurrentQueue<(DateTimeOffset At, string App, string Name)> _found = new();
    bool _disabled;
    Task? _running;

    public void Poll()
    {
        if (_disabled || _running is { IsCompleted: false }) return;
        _running = Task.Run(PollAsync);
    }

    async Task PollAsync()
    {
        UserNotificationListener listener;
        try
        {
            listener = UserNotificationListener.Current;
            if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) return;
        }
        catch (Exception)
        {
            // No package identity: this API isn't available at all.
            _disabled = true;
            return;
        }
        try
        {
            var list = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            foreach (var n in list)
            {
                if (!_seen.Add(n.Id) || n.CreationTime < _started) continue;
                var app = n.AppInfo;
                string id = app?.AppUserModelId ?? "unknown";
                string name = app?.DisplayInfo?.DisplayName is { Length: > 0 } d ? d : id;
                _found.Enqueue((n.CreationTime, id, name));
            }
            // Only remember the ones still in the notification center.
            _seen.IntersectWith(list.Select(n => n.Id));
        }
        catch (Exception) { }
    }

    public List<(DateTimeOffset At, string App, string Name)> Take()
    {
        var list = new List<(DateTimeOffset, string, string)>();
        while (_found.TryDequeue(out var x)) list.Add(x);
        return list;
    }
}
#endif
