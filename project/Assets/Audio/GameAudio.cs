using UnityEngine;
using UnityEngine.SceneManagement;

namespace AllInSect
{
    public sealed class GameAudio : MonoBehaviour
    {
        internal enum Cue
        {
            MenuClick, Deal, Check, Raise, Fold, PlayerJoined, PlayerLeft, HandEnd, Chat
        }

        [SerializeField] private AudioSource music;
        [SerializeField] private AudioSource effects;
        [SerializeField] private AudioClip menuMusic, tableMusic;
        [SerializeField, Range(0, 1)] private float menuMusicVolume = .42f, tableMusicVolume = .24f;
        [SerializeField] private AudioClip menuClick, deal, check, raise, fold, playerJoined, playerLeft, handEnd, chat;

        private static GameAudio instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (instance == null && Resources.Load<GameAudio>("GameAudio") is { } prefab)
                Instantiate(prefab);
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var clip = scene.name switch
            {
                GameSession.MenuScene => menuMusic,
                GameSession.TableScene => tableMusic,
                _ => null
            };
            if (clip == music.clip && music.isPlaying) return;
            music.Stop();
            music.clip = clip;
            if (clip == null) return;
            music.volume = clip == tableMusic ? tableMusicVolume : menuMusicVolume;
            music.Play();
        }

        internal static void PlayMenuClick() => Play(Cue.MenuClick);

        internal static void Play(Cue cue)
        {
            if (instance == null) return;
            var sound = instance;
            var clip = cue switch
            {
                Cue.MenuClick => sound.menuClick,
                Cue.Deal => sound.deal,
                Cue.Check => sound.check,
                Cue.Raise => sound.raise,
                Cue.Fold => sound.fold,
                Cue.PlayerJoined => sound.playerJoined,
                Cue.PlayerLeft => sound.playerLeft,
                Cue.HandEnd => sound.handEnd,
                Cue.Chat => sound.chat,
                _ => null
            };
            if (clip != null) sound.effects.PlayOneShot(clip);
        }
    }
}
