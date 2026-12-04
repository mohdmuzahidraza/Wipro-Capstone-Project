# EventHub – XYZ Events Pvt Ltd

An individual Wipro COE .NET Full Stack capstone: event discovery, role-based access, event publishing, bookings, seat capacity, waitlist promotion, booking history and reporting.

## Technology
- Backend: ASP.NET Core Web API (.NET 10), C#, Entity Framework Core
- Database: SQL Server / SQL Server LocalDB
- Authentication: JWT bearer tokens and ASP.NET Core password hashing
- Frontend: React 19 + Vite
- CI: GitHub Actions

## Prerequisites
1. .NET 10 SDK
2. Node.js 22 or later
3. SQL Server LocalDB (included with Visual Studio) or SQL Server Express/Developer

## Run locally (Windows)

### 1. Start the backend
Open a terminal in the repository root:

```powershell
cd backend/EventHub.Api
dotnet restore
dotnet run
```

The API runs at `http://localhost:5000` and Swagger is at `http://localhost:5000/swagger`.

The default connection string uses SQL Server LocalDB and creates `EventHubDb` automatically on first startup. To use SQL Server Express, change `ConnectionStrings:DefaultConnection` in `appsettings.json`, for example:

```text
Server=localhost\\SQLEXPRESS;Database=EventHubDb;Trusted_Connection=True;TrustServerCertificate=True
```

### 2. Start the frontend
Open a second terminal:

```powershell
cd frontend
npm install
Copy-Item .env.example .env
npm run dev
```

Open `http://localhost:5173`.

## First login
A Super Admin is seeded automatically on the first backend start:
- Email: `admin@eventhub.local`
- Password: `Admin@12345`

Change these credentials and the JWT signing key before any shared or production deployment. The seed values are configured in `backend/EventHub.Api/appsettings.json` for local development only.

## First-time setup flow
1. Sign in as the seeded Super Admin.
2. Register a normal account from the login screen (new accounts receive the Participant role).
3. Sign back in as Super Admin and open **Manage users** to promote the account to Organiser.
4. Sign in as the Organiser, create an event and publish it.
5. Sign in as a Participant and book the event. If all seats are taken, the participant is added to the waitlist.
6. Cancel a confirmed booking to promote the oldest waitlisted participant.

## Implemented API routes
- `POST /api/auth/register`, `POST /api/auth/login`
- `GET /api/events`, `GET /api/events/{id}`
- `POST /api/events`, `PUT /api/events/{id}`, `PUT /api/events/{id}/publish`, `DELETE /api/events/{id}`
- `POST /api/bookings`, `GET /api/bookings/my`, `PUT /api/bookings/{id}/cancel`
- `GET /api/notifications`, `PUT /api/notifications/{id}/read`
- `PUT /api/bookings/{id}/attendance` (event owner or Super Admin)
- `GET /api/reports/dashboard`
- `GET /api/users`, `PUT /api/users/{id}/role`
- `GET /api/health`

## GitHub Actions
The workflows in `.github/workflows` restore and build the .NET API and install/build the React frontend on pushes and pull requests to `main` and `develop`.

## Azure deployment notes
- Create an Azure App Service for the ASP.NET Core API and an Azure SQL Database.
- Set `ConnectionStrings__DefaultConnection`, `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience`, `Jwt__ExpiresMinutes`, and `ASPNETCORE_ENVIRONMENT` in App Service Configuration.
- Set the frontend `VITE_API_URL` to the deployed API URL ending in `/api`, then build and host the React `dist` output (Azure Static Web Apps is a suitable option).
- Update the API CORS policy in `Program.cs` to allow the deployed frontend origin.
- Store deployment credentials in GitHub Actions secrets; never commit secrets.

## Important scope notes
This is a runnable capstone MVP. It implements JWT login, role-based APIs, event CRUD/publishing, booking/cancellation, capacity validation, waitlist promotion, in-app notifications, attendance marking, dashboards and user-role management. Production enhancements still recommended: EF Core migrations instead of `EnsureCreated`, password reset email delivery, email reminders, attendance export, audit logs, rate limiting and stronger secret management. Attendance marking and the Azure API deployment workflow are included; Azure resources and GitHub secrets must be configured by the project owner.

## Suggested individual Git workflow
- `main`: stable version
- `develop`: integration branch
- `feature/auth`, `feature/events`, `feature/bookings`, `feature/dashboard`: feature branches

Use small commits such as `feat: add event publishing endpoint` and `fix: prevent duplicate event bookings`.
