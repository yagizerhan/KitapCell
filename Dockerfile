# KitapCell sunucu imajı: web arayüzü + API tek süreçte, veriler /data'da.
#   docker build -t kitapcell .
#   docker run -p 8080:8080 -v kitapcell-data:/data kitapcell

FROM node:26-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npx vite build --outDir /out/wwwroot --emptyOutDir

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS server
WORKDIR /src
COPY global.json Directory.Build.props KitapCell.slnx ./
COPY server/ server/
RUN dotnet publish server/src/KitapCell.Server -c Release -o /out/app
COPY --from=web /out/wwwroot /out/app/wwwroot

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=server /out/app ./
ENV Urls=http://0.0.0.0:8080 \
    KitapCell__DataDir=/data \
    ASPNETCORE_ENVIRONMENT=Production
RUN mkdir -p /data && chown app:app /data
VOLUME /data
EXPOSE 8080
# Sağlık kontrolü: GET /health (imajda curl/wget olmadığı için dışarıdan, ör. ters vekilden yapılır).
USER app
ENTRYPOINT ["dotnet", "KitapCell.Server.dll"]
