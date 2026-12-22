using UnityEngine;
using UnityEngine.EventSystems;

namespace Origem.HudMobile.Backpack
{
    /// <summary>
    /// Arrastar-e-soltar de um cartão da mochila (item da grade ou arma do
    /// equipamento): o cartão segue o dedo por cima do painel e, ao soltar,
    /// o <see cref="BackpackController"/> decide a troca de lugar (soltar
    /// sobre outra célula/slot troca os dois de posição; soltar fora volta
    /// para o lugar). Toque sem arrastar = selecionar (item) ou
    /// selecionar+equipar (arma), via HandleTap do controlador.
    /// </summary>
    public sealed class BackpackDraggable : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        /// <summary>true = cartão de arma (slot de equipamento); false = item da grade.</summary>
        public bool IsWeapon;

        /// <summary>Índice do slot de arma (0..3) ou da célula da grade (0..11).</summary>
        public int Index;

        /// <summary>Desligado pelo controlador quando a célula/slot está vazio.</summary>
        public bool DragEnabled = true;

        private BackpackController m_Controller;
        private RectTransform m_Card;
        private RectTransform m_DragLayer;
        private Vector2 m_GrabOffset;
        private bool m_Dragging;
        private bool m_Moved;

        public void Init(BackpackController controller, RectTransform card,
            RectTransform dragLayer)
        {
            m_Controller = controller;
            m_Card = card;
            m_DragLayer = dragLayer;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!DragEnabled || m_Controller == null || m_Card == null) return;
            m_Dragging = true;
            m_Moved = false;

            // O cartão sai da célula/slot e passa a flutuar sobre o painel,
            // mantendo o tamanho que tinha (px de referência do canvas).
            Vector2 size = m_Card.rect.size;
            m_Card.SetParent(m_DragLayer, false);
            m_Card.anchorMin = new Vector2(0.5f, 0.5f);
            m_Card.anchorMax = new Vector2(0.5f, 0.5f);
            m_Card.pivot = new Vector2(0.5f, 0.5f);
            m_Card.sizeDelta = size;
            m_Card.SetAsLastSibling();

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_DragLayer, eventData.position, eventData.pressEventCamera,
                    out Vector2 local))
            {
                m_Card.anchoredPosition = local;
                m_GrabOffset = Vector2.zero;
            }
            m_Controller.OnCardDragStarted(this);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!m_Dragging || m_Card == null) return;
            m_Moved = true;
            m_Controller?.OnCardDragMoved(this, eventData.position);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    m_DragLayer, eventData.position, eventData.pressEventCamera,
                    out Vector2 local))
            {
                m_Card.anchoredPosition = local - m_GrabOffset;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!m_Dragging) return;
            m_Dragging = false;
            // O controlador troca de lugar (ou não) e recoloca todos os
            // cartões nas células/slots — inclusive este.
            m_Controller?.OnCardDropped(this, eventData.position);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            // Clique depois de arrastar não é toque (o EventSystem já
            // suprime, mas a guarda deixa a intenção explícita).
            if (m_Moved || m_Dragging) { m_Moved = false; return; }
            if (!DragEnabled) return;
            m_Controller?.OnCardTapped(this);
        }

        private void OnDisable()
        {
            // Painel fechado no meio do arrasto: o controlador recoloca o
            // cartão na próxima abertura (LayoutCards).
            m_Dragging = false;
            m_Moved = false;
        }
    }
}
