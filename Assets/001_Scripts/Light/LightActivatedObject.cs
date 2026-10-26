using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Las cosas funcionan al mismo tiempo que se iluminan y SOLO cuando se iluminan."
/// Para NPCs, objetos y ambiente que están "congelados" en la oscuridad: mientras no los
/// alcanza la luz correcta, sus scripts están apagados, sus animaciones en pausa, sus partículas
/// y sonidos detenidos y sus rigidbodies congelados. En cuanto los ilumina el haz, todo arranca
/// justo donde se había quedado.
///
/// Uso típico (NPC): este componente en la raíz del NPC + arrastrar su Animator a
/// 'animatorsToPause', su script de patrulla/diálogo a 'behavioursToEnable'.
/// Para "se mueve solo mientras lo iluminas" no hace falta código: es esto.
/// </summary>
public class LightActivatedObject : Illuminable
{
    [Header("Qué se enciende al iluminarlo")]
    [Tooltip("Scripts/componentes que SOLO corren mientras está iluminado (IA del NPC, un NavMeshAgent, un Light de ambiente, un trigger de diálogo...). Este mismo componente y otros Illuminable se ignoran a propósito.")]
    [SerializeField] private List<Behaviour> behavioursToEnable = new List<Behaviour>();
    [Tooltip("Animators que se quedan en pausa (speed = 0) mientras no hay luz.")]
    [SerializeField] private List<Animator> animatorsToPause = new List<Animator>();
    [SerializeField] private List<ParticleSystem> particlesToPause = new List<ParticleSystem>();
    [SerializeField] private List<AudioSource> audioToPause = new List<AudioSource>();
    [Tooltip("Si está tildado, los Animators aceleran de 0 a su velocidad y el audio sube de 0 a su volumen en lugar de arrancar de golpe (usa el Fade In / Fade Out de arriba y se ve como el % de los Gizmos).")]
    [SerializeField] private bool rampAnimatorsAndAudio = true;
    [Tooltip("Rigidbodies que se congelan (isKinematic) mientras no hay luz. Los que ya eran kinematic de por sí se respetan.")]
    [SerializeField] private List<Rigidbody> bodiesToFreeze = new List<Rigidbody>();

    private float[] _audioOriginalVolumes;
    private float[] _animatorOriginalSpeeds;
    private bool[] _bodyOriginalKinematic;

    protected override void Awake()
    {
        base.Awake();

        _animatorOriginalSpeeds = new float[animatorsToPause.Count];
        for (int i = 0; i < animatorsToPause.Count; i++)
            _animatorOriginalSpeeds[i] = animatorsToPause[i] != null ? animatorsToPause[i].speed : 1f;

        _audioOriginalVolumes = new float[audioToPause.Count];
        for (int i = 0; i < audioToPause.Count; i++)
            _audioOriginalVolumes[i] = audioToPause[i] != null ? audioToPause[i].volume : 1f;

        _bodyOriginalKinematic = new bool[bodiesToFreeze.Count];
        for (int i = 0; i < bodiesToFreeze.Count; i++)
            _bodyOriginalKinematic[i] = bodiesToFreeze[i] != null && bodiesToFreeze[i].isKinematic;
    }

    private void Start()
    {
        // En Start (no en Awake) para que los demás componentes ya hayan terminado de inicializarse.
        Apply(false);
        if (rampAnimatorsAndAudio) OnVisualChanged(0f);
    }

    // Transición gradual: velocidad de animación y volumen siguen al % de iluminación.
    protected override void OnVisualChanged(float visual01)
    {
        if (!rampAnimatorsAndAudio) return;

        for (int i = 0; i < animatorsToPause.Count; i++)
        {
            if (animatorsToPause[i] == null) continue;
            animatorsToPause[i].speed = _animatorOriginalSpeeds[i] * visual01;
        }

        for (int i = 0; i < audioToPause.Count; i++)
        {
            var a = audioToPause[i];
            if (a == null) continue;

            if (visual01 > 0.001f)
            {
                if (!a.isPlaying)
                {
                    a.UnPause();
                    if (!a.isPlaying) a.Play();
                }
                a.volume = _audioOriginalVolumes[i] * visual01;
            }
            else
            {
                a.Pause();
            }
        }
    }

    protected override void OnActivated(bool firstTime) => Apply(true);
    protected override void OnDeactivated() => Apply(false);

    private void Apply(bool active)
    {
        foreach (var b in behavioursToEnable)
        {
            if (b == null || b == this || b is Illuminable) continue;
            b.enabled = active;
        }

        if (!rampAnimatorsAndAudio)
        {
            for (int i = 0; i < animatorsToPause.Count; i++)
            {
                if (animatorsToPause[i] == null) continue;
                animatorsToPause[i].speed = active ? _animatorOriginalSpeeds[i] : 0f;
            }
        }

        foreach (var ps in particlesToPause)
        {
            if (ps == null) continue;
            if (active) ps.Play(true);
            else ps.Pause(true);
        }

        foreach (var a in audioToPause)
        {
            if (a == null || rampAnimatorsAndAudio) continue; // con 'ramp' el audio lo maneja OnVisualChanged
            if (active)
            {
                a.UnPause();
                if (!a.isPlaying) a.Play();
            }
            else
            {
                a.Pause();
            }
        }

        for (int i = 0; i < bodiesToFreeze.Count; i++)
        {
            if (bodiesToFreeze[i] == null) continue;
            bodiesToFreeze[i].isKinematic = active ? _bodyOriginalKinematic[i] : true;
        }
    }

    protected override void DrawGizmoContent()
    {
        base.DrawGizmoContent();

        // Azul claro = todo lo que se enciende/pausa según la luz.
        Color link = new Color(0.4f, 0.8f, 1f);
        foreach (var b in behavioursToEnable) if (b != null && b != this) DrawLink(b.transform.position, link);
        foreach (var a in animatorsToPause) if (a != null) DrawLink(a.transform.position, link);
        foreach (var p in particlesToPause) if (p != null) DrawLink(p.transform.position, link);
        foreach (var s in audioToPause) if (s != null) DrawLink(s.transform.position, link);
        foreach (var r in bodiesToFreeze) if (r != null) DrawLink(r.position, link);
    }
}
