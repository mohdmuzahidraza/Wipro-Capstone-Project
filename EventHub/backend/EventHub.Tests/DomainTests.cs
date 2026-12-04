using EventHub.Api;
using Xunit;

namespace EventHub.Tests;

public class DomainTests
{
    [Fact]
    public void NewEvent_HasDraftStatus_AndKeepsCapacity()
    {
        var item = new EventItem { Title = "Dotnet Workshop", Capacity = 25 };
        Assert.Equal("Draft", item.Status);
        Assert.Equal(25, item.Capacity);
    }

    [Fact]
    public void NewBooking_DefaultsToConfirmed()
    {
        var booking = new Booking { EventId = 1, UserId = 2 };
        Assert.Equal("Confirmed", booking.Status);
    }

    [Fact]
    public void NewUser_DefaultsToParticipantRole()
    {
        var user = new User { Name = "Test", Email = "test@example.com" };
        Assert.Equal("Participant", user.Role);
    }
}
