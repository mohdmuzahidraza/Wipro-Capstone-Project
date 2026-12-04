# Deployment checklist

1. Provision Azure App Service (ASP.NET Core) and Azure SQL Database.
2. Configure database firewall/network access.
3. Add App Service settings for database connection and JWT configuration.
4. Update CORS to the production frontend URL.
5. Publish the API with `dotnet publish -c Release`.
6. Build frontend with `VITE_API_URL=https://YOUR-API.azurewebsites.net/api npm run build`.
7. Host `frontend/dist` on Azure Static Web Apps or App Service.
8. Add GitHub deployment credentials as repository secrets and protect the production environment.
9. Verify `/api/health`, Swagger (if enabled), login and booking flows.
