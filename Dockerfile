# One image, one process: build the Angular client, publish the API, serve both from the API.
FROM node:22-alpine AS client
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm install --legacy-peer-deps --no-audit --no-fund
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY Directory.Build.props TripWarRoom.slnx ./
COPY src/ ./src/
COPY tests/ ./tests/
RUN dotnet publish src/TripWarRoom.Api/TripWarRoom.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=api /app/publish ./
COPY --from=client /src/frontend/dist/frontend/browser ./wwwroot/
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    Database__Provider=Sqlite \
    ConnectionStrings__Sqlite="Data Source=/tmp/trip-war-room.db"
EXPOSE 8080
ENTRYPOINT ["dotnet", "TripWarRoom.Api.dll"]
