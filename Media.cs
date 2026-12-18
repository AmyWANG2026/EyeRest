using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using State = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace EyeRest
{
    internal interface IPlayer
    {
        bool Playing { get; }
        bool Paused { get; }
        Task<string> ContentAsync();
        Task<bool> PauseAsync();
        Task<bool> ResumeAsync();
    }

    internal sealed class WindowsPlayer : IPlayer
    {
        // Retain the original session, even when another tab in the same browser takes focus.
        readonly Session session;
        // Windows provides separate .winmd files. Adapt their completion callback without
        // requiring the merged Windows SDK reference assembly on the build machine.
        static Task<T> WaitFor<T>(Windows.Foundation.IAsyncOperation<T> operation)
        {
            var source = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed = (op, status) => {
                try { source.TrySetResult(op.GetResults()); }
                catch (Exception ex) { source.TrySetException(ex); }
            };
            return source.Task;
        }
        WindowsPlayer(Session session) { this.session = session; }
        public static async Task<IPlayer[]> ListAsync()
        {
            var manager = await WaitFor(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            return manager.GetSessions().Select(s => (IPlayer)new WindowsPlayer(s)).ToArray();
        }
        public bool Playing { get { return session.GetPlaybackInfo().PlaybackStatus == State.Playing; } }
        public bool Paused { get { return session.GetPlaybackInfo().PlaybackStatus == State.Paused; } }
        public async Task<string> ContentAsync()
        {
            var media = await WaitFor(session.TryGetMediaPropertiesAsync());
            if (media == null || String.IsNullOrWhiteSpace(media.Title)) return null;
            return String.Join("\n", media.Title, media.Artist, media.AlbumTitle, media.Subtitle);
        }
        public async Task<bool> PauseAsync() { return await WaitFor(session.TryPauseAsync()); }
        public async Task<bool> ResumeAsync() { return await WaitFor(session.TryPlayAsync()); }
    }

    internal sealed class MediaBreak
    {
        sealed class Record
        {
            public IPlayer Player;
            public string Content;
        }
        readonly Func<Task<IPlayer[]>> list;
        readonly List<Record> records = new List<Record>();
        Task pause;
        volatile bool ended;
        int playing, resumed, errors;

        public MediaBreak() : this(WindowsPlayer.ListAsync) { }
        internal MediaBreak(Func<Task<IPlayer[]>> list) { this.list = list; }

        // Bound all waits independently of the blackout timer. A missing player should never
        // hold the desktop or prevent other sessions from responding.
        static async Task<T> Within<T>(Task<T> action, int ms)
        {
            if (await Task.WhenAny(action, Task.Delay(ms)) != action) throw new TimeoutException();
            return await action;
        }
        static async Task<string> Identify(IPlayer player)
        {
            try { return await Within(player.ContentAsync(), 500); }
            catch (Exception) { return null; }
        }
        async Task PauseOne(IPlayer player)
        {
            try
            {
                if (ended || !player.Playing) return;
                Interlocked.Increment(ref playing);
                string content = await Identify(player);
                if (ended || !player.Playing) return;
                if (await Within(player.PauseAsync(), 1800))
                    lock (records) records.Add(new Record {Player=player, Content=content});
            }
            catch (Exception) { Interlocked.Increment(ref errors); }
        }
        async Task ResumeOne(Record record)
        {
            try
            {
                var p = record.Player;
                if (record.Content == null) return;
                // Some players publish Paused slightly later than the pause acknowledgement.
                for (int i = 0; i < 4 && !p.Paused; ++i) await Task.Delay(60);
                if (!p.Paused || record.Content != await Identify(p) || !p.Paused) return;
                if (await Within(p.ResumeAsync(), 1800)) Interlocked.Increment(ref resumed);
            }
            catch (Exception) { Interlocked.Increment(ref errors); }
        }
        public Task Begin()
        {
            pause = Task.Run(async delegate {
                try
                {
                    var players = await Within(list(), 1500);
                    await Task.WhenAll(players.Select(PauseOne));
                }
                catch (Exception) { Interlocked.Increment(ref errors); }
            });
            return pause;
        }
        public Task<string> EndAsync(bool resume)
        {
            ended = true;
            return Task.Run(async delegate {
                await pause;
                if (resume) await Task.WhenAll(records.Select(ResumeOne));
                if (records.Count == 0)
                    return errors > 0 ? "系统媒体控制不可用" : playing == 0 ? "未发现正在播放的媒体" : "未能暂停媒体";
                string result = "已暂停 " + records.Count + " 项";
                if (resume) result += "，已恢复 " + resumed + " 项";
                return result;
            });
        }
    }
}
