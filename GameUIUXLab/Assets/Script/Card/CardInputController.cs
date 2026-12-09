
using UnityEngine;

public class CardInputController : MonoBehaviour
{
    private enum InputState
    {
        Idle,
        Selecting,
        Targeting
    }

    private InputState currentState = InputState.Idle;

    private CardUI selectedCard;

    public void SelectCard(CardUI card)
    {
        if (card == null || card.CardInstance == null)
            return;

        selectedCard = card;
        currentState = InputState.Selecting;
    }

    public void StartTargeting()
    {
        if (currentState != InputState.Selecting)
            return;

        currentState = InputState.Targeting;
    }

    public void CancelSelection()
    {
        selectedCard = null;
        currentState = InputState.Idle;
    }
}
