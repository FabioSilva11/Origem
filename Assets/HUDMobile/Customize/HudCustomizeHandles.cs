using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Origem.HudMobile.Customize
{
    /// <summary>
    /// Alça de arrastar sobre um elemento do HUD na tela de personalização.
    /// Reivindica o gesto inteiro (down/drag) para o toque não vazar para a
    /// área de câmera nem para o controle real embaixo — arrastar aqui move o
    /// elemento, não atira/pula/anda.
    /// </summary>
    internal sealed class HudDragHandle : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal HudCustomizeController Controller;
        internal string ElementId;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Controller != null) Controller.SelectElement(ElementId);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Controller != null) Controller.SelectElement(ElementId);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Controller != null)
                Controller.DragElementByScreenDelta(ElementId, eventData.delta);
        }

        public void OnEndDrag(PointerEventData eventData) { }
    }

    /// <summary>
    /// Alça de canto (inferior direito do elemento selecionado) para
    /// redimensionar arrastando para fora/dentro. Fica por cima da alça de
    /// arrastar, então o gesto nela muda o tamanho, não a posição.
    /// </summary>
    internal sealed class HudResizeGrip : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal HudCustomizeController Controller;
        internal string ElementId;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Controller != null) Controller.BeginResize(ElementId, eventData);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Controller != null) Controller.BeginResize(ElementId, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Controller != null) Controller.ResizeToPointer(ElementId, eventData);
        }

        public void OnEndDrag(PointerEventData eventData) { }
    }

    /// <summary>
    /// Acabamento de toque dos seekbars do painel (Tamanho/Opacidade/
    /// Volume): ao pressionar/arrastar, a alça cresce um pouco, um halo
    /// branco suave aparece ao redor dela e o preenchimento clareia — o
    /// estado de toque fica claro sem neon e sem mudar função/faixa. No
    /// estado desabilitado (sem elemento selecionado), trilha e
    /// preenchimento esmaecem junto com a alça. Vive no mesmo objeto do
    /// Slider, então recebe os mesmos gestos que ele.
    /// </summary>
    internal sealed class HudSliderFeedback : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IEndDragHandler
    {
        internal Slider Slider;
        internal RectTransform Knob;
        internal Image Halo;
        internal Image Fill;
        internal Image Track;

        private bool m_Pressed;
        private float m_PressAmount;
        private float m_Dim = 1f;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Slider == null || Slider.interactable) m_Pressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            m_Pressed = false;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            m_Pressed = false;
        }

        private void OnDisable()
        {
            m_Pressed = false;
            m_PressAmount = 0f;
            Apply();
        }

        private void Update()
        {
            float pressTarget = m_Pressed ? 1f : 0f;
            float dimTarget = Slider == null || Slider.interactable ? 1f : 0.45f;
            if (Mathf.Approximately(m_PressAmount, pressTarget) &&
                Mathf.Approximately(m_Dim, dimTarget))
                return;
            float step = Time.unscaledDeltaTime * 10f;
            m_PressAmount = Mathf.MoveTowards(m_PressAmount, pressTarget, step);
            m_Dim = Mathf.MoveTowards(m_Dim, dimTarget, step);
            Apply();
        }

        private void Apply()
        {
            if (Knob != null)
            {
                float s = 1f + 0.14f * m_PressAmount;
                Knob.localScale = new Vector3(s, s, 1f);
            }
            if (Halo != null)
                Halo.color = new Color(1f, 1f, 1f,
                    0.48f * m_PressAmount * m_Dim);
            if (Fill != null)
                Fill.color = new Color(m_Dim, m_Dim, m_Dim,
                    0.94f + 0.06f * m_PressAmount);
            if (Track != null)
                Track.color = new Color(m_Dim, m_Dim, m_Dim, 1f);
        }
    }

    /// <summary>
    /// Fundo da tela de personalização: reivindica toques/arrastos fora das
    /// alças e dos botões para nada vazar para câmera/joystick/botões atrás.
    /// </summary>
    internal sealed class HudCustomizeTouchBlocker : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public void OnPointerDown(PointerEventData eventData) { }
        public void OnBeginDrag(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { }
        public void OnEndDrag(PointerEventData eventData) { }
    }
}
