using UnityEngine;

namespace DutchGame
{
    /// <summary>
    /// Represents a single 3D playing card on the table.
    /// Local +Y = card front normal (face-up when Euler(0, yaw, 0), face-down when Euler(0, yaw, 180)).
    /// </summary>
    public class CardEntity : MonoBehaviour
    {
        public static readonly Vector2 CardDimensions = new Vector2(0.135f, 0.195f);
        public const float CardThickness = 0.0010f;

        [Header("Card State")]
        public CardData Data;
        public CardOwner Owner = CardOwner.Deck;
        public int HandIndex = -1;
        public bool IsFaceUp;

        [Header("Visual References")]
        [SerializeField] private MeshRenderer _frontRenderer;
        [SerializeField] private MeshRenderer _backRenderer;
        [SerializeField] private MeshRenderer _highlightRenderer;

        private MaterialPropertyBlock _frontMpb;
        private MaterialPropertyBlock _backMpb;
        private MaterialPropertyBlock _highlightMpb;

        // Smooth animation state
        private Vector3 _targetPos;
        private Quaternion _targetRot;
        private Vector3 _basePos;
        private Quaternion _baseRot;
        private float _moveSpeed = 11f;
        private bool _isHovered;
        private bool _isSelected;
        private bool _isLevitating;
        private float _levitatePhase;
        private float _hoverLift;
        private Color _highlightColor = new Color(1f, 0.82f, 0.32f, 0.85f);
        private bool _highlightActive;

        // Arc animation support
        private bool _usingArc;
        private Vector3 _arcStartPos;
        private Quaternion _arcStartRot;
        private float _arcDuration;
        private float _arcElapsed;
        private float _arcHeight;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _frontMpb = new MaterialPropertyBlock();
            _backMpb = new MaterialPropertyBlock();
            _highlightMpb = new MaterialPropertyBlock();
            _targetPos = transform.position;
            _targetRot = transform.rotation;
            _basePos = transform.position;
            _baseRot = transform.rotation;
        }

        public void InitializeVisuals(MeshRenderer front, MeshRenderer back, MeshRenderer highlight)
        {
            _frontRenderer = front;
            _backRenderer = back;
            _highlightRenderer = highlight;
            if (_highlightRenderer != null)
                _highlightRenderer.enabled = false;
        }

        public void SetupCard(CardData data, CardFaceGenerator generator)
        {
            Data = data;
            gameObject.name = $"Card_{data.GetShortCode()}";

            if (_frontMpb == null) _frontMpb = new MaterialPropertyBlock();
            if (_backMpb == null) _backMpb = new MaterialPropertyBlock();

            if (_frontRenderer != null && generator != null)
            {
                Texture2D faceTex = generator.GetCardFaceTexture(data);
                _frontRenderer.GetPropertyBlock(_frontMpb);
                _frontMpb.SetTexture(BaseMapId, faceTex);
                _frontRenderer.SetPropertyBlock(_frontMpb);
            }

            if (_backRenderer != null && generator != null)
            {
                Texture2D backTex = generator.GetCardBackTexture();
                _backRenderer.GetPropertyBlock(_backMpb);
                _backMpb.SetTexture(BaseMapId, backTex);
                _backRenderer.SetPropertyBlock(_backMpb);
            }
        }

        public void SnapTo(Vector3 pos, Quaternion rot)
        {
            _usingArc = false;
            _basePos = pos;
            _baseRot = rot;
            _targetPos = pos;
            _targetRot = rot;
            transform.position = pos;
            transform.rotation = rot;
        }

        public void MoveTo(Vector3 pos, Quaternion rot, float duration = 0.28f, float arcHeight = 0.06f)
        {
            _basePos = pos;
            _baseRot = rot;
            _targetPos = pos;
            _targetRot = rot;

            if (duration <= 0.01f)
            {
                SnapTo(pos, rot);
                return;
            }

            _usingArc = true;
            _arcStartPos = transform.position;
            _arcStartRot = transform.rotation;
            _arcDuration = duration;
            _arcElapsed = 0f;
            _arcHeight = arcHeight;
        }

        public void SetHover(bool hovered, Color? color = null)
        {
            _isHovered = hovered;
            if (color.HasValue)
                _highlightColor = color.Value;
            RefreshHighlight();
        }

        public void SetSelected(bool selected, Color? color = null)
        {
            _isSelected = selected;
            if (color.HasValue)
                _highlightColor = color.Value;
            RefreshHighlight();
        }

        public void SetLevitating(bool levitating)
        {
            if (levitating && !_isLevitating)
                _levitatePhase = Random.Range(0f, Mathf.PI * 2f);
            _isLevitating = levitating;
        }

        public void FlashHighlight(Color color, bool active)
        {
            _highlightActive = active;
            _highlightColor = color;
            RefreshHighlight();
        }

        private void RefreshHighlight()
        {
            if (_highlightRenderer == null) return;
            bool show = _isHovered || _isSelected || _highlightActive;
            _highlightRenderer.enabled = show;
            if (show)
            {
                if (_highlightMpb == null) _highlightMpb = new MaterialPropertyBlock();
                _highlightRenderer.GetPropertyBlock(_highlightMpb);
                _highlightMpb.SetColor(BaseColorId, _highlightColor);
                _highlightMpb.SetColor(ColorId, _highlightColor);
                _highlightMpb.SetColor(EmissionColorId, _highlightColor * 1.4f);
                _highlightRenderer.SetPropertyBlock(_highlightMpb);
            }
        }

        private void Update()
        {
            float targetLift = (_isHovered && !_isLevitating) ? 0.018f : 0f;
            _hoverLift = Mathf.Lerp(_hoverLift, targetLift, Time.deltaTime * 16f);

            float levitateBob = _isLevitating ? Mathf.Sin(Time.time * 2.6f + _levitatePhase) * 0.008f : 0f;

            if (_usingArc)
            {
                _arcElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_arcElapsed / _arcDuration);
                // Smooth cubic ease-out
                float ease = 1f - Mathf.Pow(1f - t, 3f);

                Vector3 linearPos = Vector3.Lerp(_arcStartPos, _targetPos, ease);
                float parabola = 4f * t * (1f - t) * _arcHeight;
                linearPos.y += parabola + _hoverLift + levitateBob;

                transform.position = linearPos;
                transform.rotation = Quaternion.Slerp(_arcStartRot, _targetRot, ease);

                if (t >= 1f)
                    _usingArc = false;
            }
            else
            {
                Vector3 desiredPos = _basePos + Vector3.up * (_hoverLift + levitateBob);
                transform.position = Vector3.Lerp(transform.position, desiredPos, Time.deltaTime * _moveSpeed);
                transform.rotation = Quaternion.Slerp(transform.rotation, _baseRot, Time.deltaTime * _moveSpeed);
            }
        }

        public static Quaternion GetFlatRotation(bool faceUp, float yawDegrees = 0f)
        {
            return faceUp
                ? Quaternion.Euler(0f, yawDegrees, 0f)
                : Quaternion.Euler(0f, yawDegrees, 180f);
        }

        /// <summary>
        /// Builds a clean 3D Card GameObject procedurally so no external mesh is needed.
        /// </summary>
        public static CardEntity CreateCardObject(Transform parent, Material cardFaceMat, Material cardBackMat, Material cardEdgeMat, Material highlightMat)
        {
            GameObject root = new GameObject("Card");
            root.transform.SetParent(parent, false);

            float w = CardDimensions.x;
            float h = CardDimensions.y;
            float thick = CardThickness;

            // Core slim body (gives visible thin ivory side edges)
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(w, thick, h);
            Object.Destroy(body.GetComponent<Collider>());
            MeshRenderer bodyMr = body.GetComponent<MeshRenderer>();
            if (cardEdgeMat != null) bodyMr.sharedMaterial = cardEdgeMat;

            // Front face quad (+Y normal, top toward +Z)
            GameObject front = GameObject.CreatePrimitive(PrimitiveType.Quad);
            front.name = "FrontFace";
            front.transform.SetParent(root.transform, false);
            front.transform.localPosition = new Vector3(0f, thick * 0.5f + 0.0002f, 0f);
            front.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            front.transform.localScale = new Vector3(w, h, 1f);
            Object.Destroy(front.GetComponent<Collider>());
            MeshRenderer frontMr = front.GetComponent<MeshRenderer>();
            if (cardFaceMat != null) frontMr.sharedMaterial = cardFaceMat;

            // Back face quad (-Y normal)
            GameObject back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            back.name = "BackFace";
            back.transform.SetParent(root.transform, false);
            back.transform.localPosition = new Vector3(0f, -thick * 0.5f - 0.0002f, 0f);
            back.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            back.transform.localScale = new Vector3(w, h, 1f);
            Object.Destroy(back.GetComponent<Collider>());
            MeshRenderer backMr = back.GetComponent<MeshRenderer>();
            if (cardBackMat != null) backMr.sharedMaterial = cardBackMat;

            // Subtle outline halo slightly bigger than the card
            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            halo.name = "HighlightRim";
            halo.transform.SetParent(root.transform, false);
            halo.transform.localScale = new Vector3(w + 0.011f, thick * 0.65f, h + 0.011f);
            Object.Destroy(halo.GetComponent<Collider>());
            MeshRenderer haloMr = halo.GetComponent<MeshRenderer>();
            if (highlightMat != null) haloMr.sharedMaterial = highlightMat;
            haloMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            haloMr.enabled = false;

            // Single clean raycast collider on root
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(w + 0.006f, 0.014f, h + 0.006f);
            col.center = Vector3.zero;

            CardEntity entity = root.AddComponent<CardEntity>();
            entity.InitializeVisuals(frontMr, backMr, haloMr);
            return entity;
        }
    }
}
