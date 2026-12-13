FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/Directory.Build.props backend/
COPY backend/src/SoulChallenge.Domain/*.csproj backend/src/SoulChallenge.Domain/
COPY backend/src/SoulChallenge.Domain/packages.lock.json backend/src/SoulChallenge.Domain/
COPY backend/src/SoulChallenge.Application/*.csproj backend/src/SoulChallenge.Application/
COPY backend/src/SoulChallenge.Application/packages.lock.json backend/src/SoulChallenge.Application/
COPY backend/src/SoulChallenge.Infrastructure/*.csproj backend/src/SoulChallenge.Infrastructure/
COPY backend/src/SoulChallenge.Infrastructure/packages.lock.json backend/src/SoulChallenge.Infrastructure/
COPY backend/src/SoulChallenge.API/*.csproj backend/src/SoulChallenge.API/
COPY backend/src/SoulChallenge.API/packages.lock.json backend/src/SoulChallenge.API/
RUN dotnet restore backend/src/SoulChallenge.API --locked-mode
COPY backend/src backend/src
COPY database/seed database/seed
RUN dotnet publish backend/src/SoulChallenge.API --no-restore -c Release -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SoulChallenge.API.dll"]
