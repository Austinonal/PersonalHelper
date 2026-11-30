using System;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Media.Control;

internal sealed class SystemMedia {
    GlobalSystemMediaTransportControlsSessionManager manager;
    static Task<T> Result<T>(IAsyncOperation<T> operation) {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed = (op, status) => {
            try { completion.TrySetResult(op.GetResults()); }
            catch(Exception ex) { completion.TrySetException(ex); }
        };
        return completion.Task;
    }
    public async Task<string[]> Read() {
        if(manager == null) manager = await Result(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        var session = manager.GetCurrentSession();
        if(session == null) return new[]{"ยังไม่มีเพลง", "เปิดเพลงใน Spotify หรือเบราว์เซอร์", ""};
        var info = await Result(session.TryGetMediaPropertiesAsync());
        bool playing = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        return new[]{String.IsNullOrWhiteSpace(info.Title)?"สื่อที่กำลังเปิด":info.Title,info.Artist,playing?"playing":"paused"};
    }
    public async Task Control(int direction) {
        var session = manager == null ? null : manager.GetCurrentSession();
        if(session == null) throw new InvalidOperationException("เปิดเพลงในแอปที่รองรับ Windows media controls ก่อน");
        bool ok = await Result(direction<0 ? session.TrySkipPreviousAsync() : direction>0 ? session.TrySkipNextAsync() : session.TryTogglePlayPauseAsync());
        if(!ok) throw new InvalidOperationException("แอปเล่นสื่อไม่รองรับคำสั่งนี้");
    }
}
