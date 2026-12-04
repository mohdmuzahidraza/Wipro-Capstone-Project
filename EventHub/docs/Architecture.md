# EventHub Architecture

React SPA → ASP.NET Core Web API → application endpoint/business logic → Entity Framework Core → SQL Server.

JWT contains the user ID, email, display name and role. The API validates the bearer token and enforces role policies (`SuperAdmin`, `Organiser`, `Participant`). New public registrations are Participants. A Super Admin promotes users to Organiser.

Core entities: User, EventItem, Booking. A booking is `Confirmed`, `Waitlisted`, `Cancelled` or `Attended` (the last status is reserved for the attendance enhancement). Capacity is checked inside a serializable database transaction. A cancellation of a confirmed booking promotes the oldest waitlisted booking.
