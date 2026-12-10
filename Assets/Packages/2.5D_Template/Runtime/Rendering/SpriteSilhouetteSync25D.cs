using UnityEngine;

namespace Template25D.Rendering
{
    /// <summary>
    /// Keeps an occluded silhouette SpriteRenderer synchronized with its parent character SpriteRenderer
    /// (sprite frame + flipX) so the occluded outline always matches the active animation frame.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(SpriteRenderer))]
    public class SpriteSilhouetteSync25D : MonoBehaviour
    {
        public SpriteRenderer sourceRenderer;

        private SpriteRenderer _silhouetteRenderer;

        private void OnEnable()
        {
            _silhouetteRenderer = GetComponent<SpriteRenderer>();
            if (sourceRenderer == null && transform.parent != null)
                sourceRenderer = transform.parent.GetComponent<SpriteRenderer>();
            SyncNow();
        }

        private void LateUpdate()
        {
            SyncNow();
        }

        public void SyncNow()
        {
            if (sourceRenderer == null || _silhouetteRenderer == null)
                return;

            _silhouetteRenderer.sprite = sourceRenderer.sprite;
            _silhouetteRenderer.flipX = sourceRenderer.flipX;
            _silhouetteRenderer.flipY = sourceRenderer.flipY;
            _silhouetteRenderer.enabled = sourceRenderer.enabled;
        }
    }
}
