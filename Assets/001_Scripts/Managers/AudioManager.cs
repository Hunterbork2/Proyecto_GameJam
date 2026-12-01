using System.Collections;
using UnityEngine;


// Sonido global del juego: música (dos capas, calma y tensa, con transición), efectos de sonido puntuales
// (que dispara solo, escuchando EventBus) y los "blips" de voz de los diálogos.

// Persistente entre escenas (Singleton, no SceneSingleton): se crea una vez (ej: en el MainMenu) y sigue vivo durante
// todos los niveles, por eso es el lugar correcto para el volumen global. El volumen se guarda en PlayerPrefs.

// OJO: necesita sus AudioSource asignados en el Inspector (Music Calm, Music Tense, Sfx, Stinger). Si el objeto se crea
// "solo" porque algún script pidió AudioManager.Instance y no había ninguno en la escena, queda sin fuentes y no suena.

public class AudioManager : Singleton<AudioManager>
{
    [Header("Fuentes de audio")]
    [SerializeField] private AudioSource musicSourceCalm;
    [SerializeField] private AudioSource musicSourceTense;
    [SerializeField] private AudioSource sfxSource;
    [Tooltip("Fuente DEDICADA para los 'stingers' de fin de nivel (Game Over / Nivel Completado), separada del sfxSource genérico. Ventaja para diagnosticar: podés seleccionar esta fuente en el Inspector durante Play y ver si 'Is Playing' se prende justo cuando debería — si no se prende nunca, el problema está en que no llega el evento o el clip no está asignado, no en el audio en sí.")]
    [SerializeField] private AudioSource stingerSource;
    [Tooltip("Fuente para los 'blips' de voz del diálogo. Si la dejas vacía se crea sola. Es aparte del sfxSource porque cada blip varía de tono (pitch), y el pitch es de la fuente, no del clip: así no afecta a los demás efectos. Respeta los volúmenes Master y SFX.")]
    [SerializeField] private AudioSource voiceSource;

    [Header("Clips SFX")]
    [SerializeField] private AudioClip lightModeChangedClip;
    [SerializeField] private AudioClip lightToggledClip;
    [SerializeField] private AudioClip headDetachedClip;
    [SerializeField] private AudioClip headAttachedClip;
    [SerializeField] private AudioClip focusRechargedClip;
    [SerializeField] private AudioClip focusDepletedClip;
    [SerializeField] private AudioClip focusDeniedClip;
    [SerializeField] private AudioClip clueRevealedClip;
    [SerializeField] private AudioClip puzzleSolvedClip;
    [SerializeField] private AudioClip levelCompletedClip;
    [SerializeField] private AudioClip itemPickedUpClip;

    [Header("Transición de música")]
    [SerializeField] private float fadeDuration = 1.5f;

    [Header("Volumen (0-1, persiste en PlayerPrefs)")]
    [Range(0f, 1f)] [SerializeField] private float masterVolume = 1f;
    [Range(0f, 1f)] [SerializeField] private float musicVolume = 1f;
    [Range(0f, 1f)] [SerializeField] private float sfxVolume = 1f;

    private const string MasterVolumeKey = "audio_master_volume";
    private const string MusicVolumeKey = "audio_music_volume";
    private const string SfxVolumeKey = "audio_sfx_volume";

    // Mezcla calma/tensa actual (0-1 cada una), independiente del volumen global —
    // FadeMusic ya no toca AudioSource.volume directo, actualiza esto y deja que
    // ApplyVolumes() combine todo (intensidad × master × music).
    private float _calmIntensity = 1f;
    private float _tenseIntensity = 0f;

    // Multiplicador temporal de música (0-1), separado de 'musicVolume'. Se usa para
    // bajar la música durante cutscenes/videos SIN tocar la preferencia guardada del
    // jugador en PlayerPrefs — musicVolume es "cuánto quiere el jugador de música",
    // esto es "cuánto se permite sonar ahora mismo por una razón puntual".
    private float _musicDuckMultiplier = 1f;

    private Coroutine _fadeRoutine;
    private Coroutine _duckRoutine;

    public float MasterVolume { get => masterVolume; set { masterVolume = Mathf.Clamp01(value); ApplyVolumes(); SaveVolumes(); } }
    public float MusicVolume { get => musicVolume; set { musicVolume = Mathf.Clamp01(value); ApplyVolumes(); SaveVolumes(); } }
    public float SfxVolume { get => sfxVolume; set { sfxVolume = Mathf.Clamp01(value); ApplyVolumes(); SaveVolumes(); } }

    // Wrappers como métodos comunes (no solo las properties de arriba) para que
    // Slider.OnValueChanged los pueda apuntar directo desde el inspector sin lío.
    public void SetMasterVolume(float value) => MasterVolume = value;
    public void SetMusicVolume(float value) => MusicVolume = value;
    public void SetSfxVolume(float value) => SfxVolume = value;

    protected override void Awake()
    {
        base.Awake();
        if (voiceSource == null)
        {
            voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
            voiceSource.spatialBlend = 0f; // 2D
        }
        LoadVolumes();
        ApplyVolumes();
    }

    private void LoadVolumes()
    {
        masterVolume = PlayerPrefs.GetFloat(MasterVolumeKey, masterVolume);
        musicVolume = PlayerPrefs.GetFloat(MusicVolumeKey, musicVolume);
        sfxVolume = PlayerPrefs.GetFloat(SfxVolumeKey, sfxVolume);
    }

    private void SaveVolumes()
    {
        PlayerPrefs.SetFloat(MasterVolumeKey, masterVolume);
        PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
        PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
        PlayerPrefs.Save();
    }

    private void ApplyVolumes()
    {
        if (musicSourceCalm != null) musicSourceCalm.volume = _calmIntensity * masterVolume * musicVolume * _musicDuckMultiplier;
        if (musicSourceTense != null) musicSourceTense.volume = _tenseIntensity * masterVolume * musicVolume * _musicDuckMultiplier;
        if (sfxSource != null) sfxSource.volume = masterVolume * sfxVolume;
        if (stingerSource != null) stingerSource.volume = masterVolume * sfxVolume; // el stinger cuenta como SFX a los fines del volumen
        if (voiceSource != null) voiceSource.volume = masterVolume * sfxVolume;
    }

    
    // Baja (o restaura) la música a un multiplicador temporal, sin tocar la preferencia
    // guardada del jugador. Llamalo con 0f justo antes de reproducir el video, y con 1f
    // cuando termine (ver VideoCutscenePlayer, que ya lo hace automático).
    
    public void SetMusicDuck(float targetMultiplier, float fadeDuration = 0.3f)
    {
        if (_duckRoutine != null) StopCoroutine(_duckRoutine);
        targetMultiplier = Mathf.Clamp01(targetMultiplier);

        if (fadeDuration <= 0f)
        {
            _musicDuckMultiplier = targetMultiplier;
            ApplyVolumes();
            return;
        }

        _duckRoutine = StartCoroutine(FadeDuck(targetMultiplier, fadeDuration));
    }

    private IEnumerator FadeDuck(float target, float duration)
    {
        float start = _musicDuckMultiplier;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            _musicDuckMultiplier = Mathf.Lerp(start, target, t / duration);
            ApplyVolumes();
            yield return null;
        }
        _musicDuckMultiplier = target;
        ApplyVolumes();
    }

    
    // Cambia el tema musical actual (ej: llamalo desde el MainMenu para su tema, y
    // desde cada nivel — ej: en el Awake de tu propio script de nivel — para el suyo).
    // Como AudioManager es persistente, sin esto la música del menú seguiría sonando
    // para siempre en todos los niveles. 'tenseClip' puede ser null si ese nivel no
    // tiene una versión "tensa" separada.
    
    public void PlayMusic(AudioClip calmClip, AudioClip tenseClip)
    {
        if (musicSourceCalm != null)
        {
            musicSourceCalm.clip = calmClip;
            musicSourceCalm.loop = true;
            musicSourceCalm.Play();
        }
        if (musicSourceTense != null)
        {
            musicSourceTense.clip = tenseClip;
            musicSourceTense.loop = true;
            if (tenseClip != null) musicSourceTense.Play();
        }

        _calmIntensity = 1f;
        _tenseIntensity = 0f;
        ApplyVolumes();
    }

    private void OnEnable()
    {
        EventBus.OnLightModeChanged += HandleLightModeChanged;
        EventBus.OnLightToggled += HandleLightToggled;
        EventBus.OnHeadDetached += HandleHeadDetached;
        EventBus.OnFocusRecharged += HandleFocusRecharged;
        EventBus.OnFocusDepleted += HandleFocusDepleted;
        EventBus.OnFocusDenied += HandleFocusDenied;
        EventBus.OnClueRevealed += HandleClueRevealed;
        EventBus.OnPuzzleSolved += HandlePuzzleSolved;
        EventBus.OnLevelCompleted += HandleLevelCompleted;
        EventBus.OnItemAdded += HandleItemAdded;
    }

    private void OnDisable()
    {
        EventBus.OnLightModeChanged -= HandleLightModeChanged;
        EventBus.OnLightToggled -= HandleLightToggled;
        EventBus.OnHeadDetached -= HandleHeadDetached;
        EventBus.OnFocusRecharged -= HandleFocusRecharged;
        EventBus.OnFocusDepleted -= HandleFocusDepleted;
        EventBus.OnFocusDenied -= HandleFocusDenied;
        EventBus.OnClueRevealed -= HandleClueRevealed;
        EventBus.OnPuzzleSolved -= HandlePuzzleSolved;
        EventBus.OnLevelCompleted -= HandleLevelCompleted;
        EventBus.OnItemAdded -= HandleItemAdded;
    }

    // El jugador anuncia su estado inicial en el primer frame (para inicializar el HUD): eso no debe sonar.
    private void HandleLightModeChanged(LightModeSO mode)
    {
        if (Time.timeSinceLevelLoad > 0.5f) PlaySfx(lightModeChangedClip);
    }

    private void HandleLightToggled(bool on)
    {
        if (Time.timeSinceLevelLoad > 0.5f) PlaySfx(lightToggledClip);
    }
    private void HandleHeadDetached(bool detached) => PlaySfx(detached ? headDetachedClip : headAttachedClip);
    private void HandleFocusRecharged(float bars) => PlaySfx(focusRechargedClip);
    private void HandleFocusDepleted() => PlaySfx(focusDepletedClip);
    private void HandleFocusDenied() => PlaySfx(focusDeniedClip);
    private void HandleClueRevealed(string clueId) => PlaySfx(clueRevealedClip);
    private void HandlePuzzleSolved(string puzzleId) => PlaySfx(puzzleSolvedClip);
    private void HandleItemAdded(ItemSO item, int newTotal) => PlaySfx(itemPickedUpClip);

    private void HandleLevelCompleted()
    {
        StopMusicImmediate();
        PlayStinger(levelCompletedClip);
    }

    private void StopMusicImmediate()
    {
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _calmIntensity = 0f;
        _tenseIntensity = 0f;
        ApplyVolumes();
        if (musicSourceCalm != null) musicSourceCalm.Stop();
        if (musicSourceTense != null) musicSourceTense.Stop();
    }

    private void PlayStinger(AudioClip clip)
    {
        if (clip == null || stingerSource == null) return;
        stingerSource.Stop();
        stingerSource.clip = clip;
        stingerSource.loop = false;
        stingerSource.Play();
    }

    //Cambia entre la capa de música calma y la tensa (ej: llámalo desde un puzzle o una zona oscura)
    public void SetTension(bool tense)
    {
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(FadeMusic(tense));
    }

    private IEnumerator FadeMusic(bool tense)
    {
        float t = 0f;
        float startCalm = _calmIntensity;
        float startTense = _tenseIntensity;
        float targetCalm = tense ? 0f : 1f;
        float targetTense = tense ? 1f : 0f;

        while (t < fadeDuration)
        {
            t += Time.deltaTime;
            float ratio = t / fadeDuration;
            _calmIntensity = Mathf.Lerp(startCalm, targetCalm, ratio);
            _tenseIntensity = Mathf.Lerp(startTense, targetTense, ratio);
            ApplyVolumes();
            yield return null;
        }
    }

    //Un blip de voz del diálogo. 'pitch' lo varía por carácter para que no suene robótico
    public void PlayVoiceBlip(AudioClip clip, float volumeScale = 1f, float pitch = 1f)
    {
        if (clip == null || voiceSource == null) return;
        voiceSource.pitch = pitch;
        voiceSource.PlayOneShot(clip, volumeScale);
    }

    public void PlaySfx(AudioClip clip)
    {
        if (clip == null || sfxSource == null) return;
        sfxSource.PlayOneShot(clip);
    }
}
