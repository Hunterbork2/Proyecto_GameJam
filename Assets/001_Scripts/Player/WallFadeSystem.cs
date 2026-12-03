using System.Collections.Generic;
using UnityEngine;


// Detecta paredes/objetos entre la cámara y el jugador y reduce su alpha
// temporalmente para que el jugador siga siendo visible al entrar a una sala.
// Requiere que los materiales de las paredes usen un shader con soporte de
// transparencia (Render Mode > Transparent o Universal Render Pipeline/Lit
// con Surface Type > Transparent).

public class WallFadeSystem : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Transform player;

    [Header("Detección")]
    [SerializeField] private LayerMask wallLayer;
    [Tooltip("Grosor del 'cono' de raycast entre cámara y jugador (usa varios puntos, no solo el centro)")]
    [SerializeField] private float raycastRadius = 0.4f;

    [Header("Fade")]
    [SerializeField] private float fadedAlpha = 0.25f;
    [SerializeField] private float fadeSpeed = 6f;

    [SerializeField] private float alphaTarget =1f;

    private Dictionary<Renderer, Material[]> _originalMaterialsCache = new Dictionary<Renderer, Material[]>();
    private HashSet<Renderer> _currentlyFaded = new HashSet<Renderer>();
    private HashSet<Renderer> _hitThisFrame = new HashSet<Renderer>();

    private void Awake()
    {
        if (targetCamera == null) targetCamera = Camera.main;
    }

    private void Update()
    {
        if (player == null || targetCamera == null) return;

        _hitThisFrame.Clear();
        DetectWallsBetweenCameraAndPlayer();
        RestoreUnhitWalls();
        AnimateFades();
    }

    private void DetectWallsBetweenCameraAndPlayer()
    {
        Vector3 origin = targetCamera.transform.position;
        Vector3 targetPoint = player.position + Vector3.up * 1f; // apunta más o menos al torso
        Vector3 direction = targetPoint - origin;
        float distance = direction.magnitude;

        // SphereCast en vez de Raycast simple para cubrir mejor el volumen entre cámara y jugador
        RaycastHit[] hits = Physics.SphereCastAll(origin, raycastRadius, direction.normalized, distance, wallLayer);

        foreach (var hit in hits)
        {
            Renderer rend = hit.collider.GetComponentInChildren<Renderer>();
            if (rend == null) continue;

            _hitThisFrame.Add(rend);

            if (!_currentlyFaded.Contains(rend))
            {
                CacheOriginalMaterials(rend);
                _currentlyFaded.Add(rend);
            }
        }
    }

    private void RestoreUnhitWalls()
    {
        var toRestore = new List<Renderer>();
        foreach (var rend in _currentlyFaded)
        {
            if (!_hitThisFrame.Contains(rend))
                toRestore.Add(rend);
        }

        foreach (var rend in toRestore)
        {
            _currentlyFaded.Remove(rend);
        }
    }

    private void AnimateFades()
    {
        // Fade hacia transparente para las paredes actualmente entre cámara y jugador
        foreach (var rend in _currentlyFaded)
        {
            SetAlpha(rend, fadedAlpha, fadeSpeed * Time.deltaTime);
        }

        // Fade de vuelta hacia opaco para las que ya no bloquean la vista
        var restoring = new List<Renderer>(_originalMaterialsCache.Keys);
        foreach (var rend in restoring)
        {
            if (_currentlyFaded.Contains(rend)) continue;

            bool fullyRestored = SetAlpha(rend, alphaTarget, fadeSpeed * Time.deltaTime);
            if (fullyRestored)
            {
                _originalMaterialsCache.Remove(rend);
            }
        }
    }

    private void CacheOriginalMaterials(Renderer rend)
    {
        if (_originalMaterialsCache.ContainsKey(rend)) return;
        _originalMaterialsCache[rend] = rend.materials; // instancia copias únicas por renderer
    }

    //Interpola el alpha del material hacia el target. Devuelve true si ya llegó a alpha 1 (opaco)
    private bool SetAlpha(Renderer rend, float targetAlpha, float step)
    {
        bool reachedTarget = true;
        var mats = rend.materials;

        foreach (var mat in mats)
        {
            if (!mat.HasProperty("_Color")) continue;

            Color c = mat.color;
            float newAlpha = Mathf.MoveTowards(c.a, targetAlpha, step);
            if (!Mathf.Approximately(newAlpha, targetAlpha)) reachedTarget = false;

            mat.color = new Color(c.r, c.g, c.b, newAlpha);
        }

        return reachedTarget;
    }
}
