# KitapCell sunucu imajı: web arayüzü + API tek süreçte, veriler /data'da.
#   docker build -t kitapcell .
#   docker run -p 8080:8080 -v kitapcell-data:/data kitapcell

# Derleme aşamaları yapı makinesinin mimarisinde çalışır (öykünme yok); .NET çıktısı hedef mimari için üretilir.
FROM --platform=$BUILDPLATFORM node:22-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npx vite build --outDir /out/wwwroot --emptyOutDir

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS server
ARG TARGETARCH
WORKDIR /src
COPY global.json Directory.Build.props KitapCell.slnx ./
COPY server/ server/
RUN dotnet publish server/src/KitapCell.Server -c Release -a $TARGETARCH --self-contained false -o /out/app
COPY --from=web /out/wwwroot /out/app/wwwroot

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Saat dilimi veritabanı: iade tarihleri yerel gün sonuna göre hesaplanır (Europe/Istanbul vb.).
# Yoksa .NET saat dilimini bulamaz ve UTC'ye düşer; tarihler saatlerce kayar.
RUN apt-get update \
 && apt-get install -y --no-install-recommends tzdata \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=server /out/app ./
ENV Urls=http://0.0.0.0:8080 \
    KitapCell__DataDir=/data \
    ASPNETCORE_ENVIRONMENT=Production \
    TZ=Europe/Istanbul
RUN mkdir -p /data && chown app:app /data
VOLUME /data
EXPOSE 8080
# Sağlık kontrolü: GET /health (imajda curl/wget olmadığı için dışarıdan, ör. ters vekilden yapılır).
USER app
ENTRYPOINT ["dotnet", "KitapCell.Server.dll"]
