using KotoList.Core.Abstractions;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace KotoList.WinUI.Services;

/// <summary>
/// パッケージに入れた音のファイルを鳴らす <see cref="ISoundEffects"/>。
/// </summary>
public sealed class MediaSoundEffects : ISoundEffects, IDisposable
{
    private readonly Lazy<MediaPlayer> taskCompleted = new(() => CreatePlayer("ms-appx:///Assets/Sounds/TaskCompleted.wav"));

    public void PlayTaskCompleted()
    {
        var player = taskCompleted.Value;
        player.PlaybackSession.Position = TimeSpan.Zero;
        player.Play();
    }

    public void Dispose()
    {
        if (taskCompleted.IsValueCreated)
        {
            taskCompleted.Value.Dispose();
        }
    }

    private static MediaPlayer CreatePlayer(string uri) => new()
    {
        Source = MediaSource.CreateFromUri(new Uri(uri)),
        AudioCategory = MediaPlayerAudioCategory.SoundEffects,
        // システムのメディア コントロール（音量の表示など）には出さない
        CommandManager = { IsEnabled = false },
    };
}
