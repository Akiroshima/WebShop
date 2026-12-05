# syntax=docker/dockerfile:1
# =====================================================================
# «Муркет» — один образ: Angular-клиент и бэкенд в одном контейнере.
#
# Стадия client собирает Angular-приложение, стадия api публикует ASP.NET Core,
# runtime — aspnet:10.0: опубликованное приложение + сборка клиента в wwwroot.
# Kestrel слушает 80-й порт и отдаёт и /api/v1, и SPA (образ собирает Amvera
# по этому файлу — см. amvera.yml).
# =====================================================================

# ---------- Стадия 1: клиент (Angular) ----------
FROM node:22-bookworm-slim AS client
WORKDIR /client
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

# ---------- Стадия 2: бэкенд (публикация API) ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY src/api/MurketApi.Domain/MurketApi.Domain.csproj src/api/MurketApi.Domain/
COPY src/api/MurketApi.Application/MurketApi.Application.csproj src/api/MurketApi.Application/
COPY src/api/MurketApi.Infrastructure/MurketApi.Infrastructure.csproj src/api/MurketApi.Infrastructure/
COPY src/api/MurketApi/MurketApi.csproj src/api/MurketApi/
RUN dotnet restore src/api/MurketApi/MurketApi.csproj
COPY src/api/ src/api/
RUN dotnet publish src/api/MurketApi/MurketApi.csproj -c Release --no-restore -o /app -p:UseAppHost=false

# ---------- Стадия 3: runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:80
EXPOSE 80
COPY --from=api /app .
COPY --from=client /client/dist/murket/browser ./wwwroot
ENTRYPOINT ["dotnet", "MurketApi.dll"]
