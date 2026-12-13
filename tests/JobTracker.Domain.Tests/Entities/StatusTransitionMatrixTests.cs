using JobTracker.Domain.Common;
using JobTracker.Domain.Entities;
using JobTracker.Domain.Enums;
using static JobTracker.Domain.Enums.ApplicationStatus;

namespace JobTracker.Domain.Tests.Entities;

/// <summary>
/// Every from → to pair against the workflow documented in the README, so adding a status or a transition can't
/// change the workflow without this table (and the README) being updated too.
/// </summary>
public class StatusTransitionMatrixTests
{
    private static readonly Dictionary<ApplicationStatus, ApplicationStatus[]> Documented = new()
    {
        [Wishlist] = [Applied, Withdrawn],
        [Applied] = [Interviewing, Offer, Rejected, Withdrawn],
        [Interviewing] = [Offer, Rejected, Withdrawn],
        [Offer] = [Accepted, Declined, Rejected],
        [Accepted] = [],
        [Declined] = [],
        [Rejected] = [],
        [Withdrawn] = [],
    };

    public static TheoryData<ApplicationStatus, ApplicationStatus> AllPairs()
    {
        var data = new TheoryData<ApplicationStatus, ApplicationStatus>();
        foreach (var from in Enum.GetValues<ApplicationStatus>())
            foreach (var to in Enum.GetValues<ApplicationStatus>())
                data.Add(from, to);
        return data;
    }

    [Fact]
    public void Table_CoversEveryStatus()
    {
        Assert.Equal(Enum.GetValues<ApplicationStatus>().Order(), Documented.Keys.Order());
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void ChangeStatus_MatchesTheDocumentedWorkflow(ApplicationStatus from, ApplicationStatus to)
    {
        var app = TestData.InStatus(from);
        var historyCount = app.StatusHistory.Count;
        var allowed = Documented[from].Contains(to);

        Assert.Equal(allowed, JobApplication.CanTransition(from, to));
        if (allowed)
        {
            app.ChangeStatus(to);
            Assert.Equal(to, app.Status);
            Assert.Equal(historyCount + 1, app.StatusHistory.Count);
            Assert.Equal(JobApplication.IsTerminal(to), app.IsClosed);
        }
        else
        {
            Assert.Throws<BusinessConflictException>(() => app.ChangeStatus(to));
            Assert.Equal(from, app.Status);
            Assert.Equal(historyCount, app.StatusHistory.Count);
        }
    }

    [Fact]
    public void TerminalStatuses_AreExactlyThoseWithNoWayOut()
    {
        foreach (var (status, targets) in Documented)
            Assert.Equal(targets.Length == 0, JobApplication.IsTerminal(status));
    }
}
