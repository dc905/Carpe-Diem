# Build: docker build -t carpe-diem .
# Run:   docker run -p 8080:8080 -e ConnectionStrings__Default="postgresql://..." carpe-diem

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore first so this layer is cached until a project file changes.
COPY Directory.Build.props ./
COPY src/CarpeDiem.Core/CarpeDiem.Core.csproj src/CarpeDiem.Core/
COPY src/CarpeDiem.Data/CarpeDiem.Data.csproj src/CarpeDiem.Data/
COPY src/CarpeDiem.Web/CarpeDiem.Web.csproj src/CarpeDiem.Web/
RUN dotnet restore src/CarpeDiem.Web/CarpeDiem.Web.csproj

COPY src/ src/
RUN dotnet publish src/CarpeDiem.Web/CarpeDiem.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# Run as the image's built-in non-root user (data/ is only used when no database is configured).
RUN mkdir -p /app/data && chown app /app/data
USER app
ENTRYPOINT ["dotnet", "CarpeDiem.Web.dll"]
