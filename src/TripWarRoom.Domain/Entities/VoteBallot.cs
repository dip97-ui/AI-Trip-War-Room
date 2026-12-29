namespace TripWarRoom.Domain.Entities;

public class VoteBallot
{
    private VoteBallot() { }

    internal VoteBallot(Guid voteId, Guid userId, Guid choiceItemId, DateTimeOffset castAt)
    {
        VoteId = voteId;
        UserId = userId;
        ChoiceItemId = choiceItemId;
        CastAt = castAt;
    }

    public Guid VoteId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid ChoiceItemId { get; private set; }
    public DateTimeOffset CastAt { get; private set; }
}
