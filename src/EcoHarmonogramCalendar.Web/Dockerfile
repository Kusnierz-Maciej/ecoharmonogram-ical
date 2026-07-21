# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /repo

COPY Directory.Packages.props .
COPY src/EcoHarmonogramApiClient/EcoHarmonogramApiClient.csproj src/EcoHarmonogramApiClient/
COPY src/EcoHarmonogramCalendar.Web/EcoHarmonogramCalendar.Web.csproj src/EcoHarmonogramCalendar.Web/
RUN dotnet restore src/EcoHarmonogramCalendar.Web/EcoHarmonogramCalendar.Web.csproj

COPY src/ src/
RUN dotnet publish src/EcoHarmonogramCalendar.Web/EcoHarmonogramCalendar.Web.csproj \
    -c Release \
    -r linux-x64 \
    --no-self-contained \
    -o /app/publish \
    --no-restore

FROM base AS final
WORKDIR /app

RUN addgroup --system appgroup && adduser --system --ingroup appgroup appuser
USER appuser

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "EcoHarmonogramCalendar.Web.dll"]
