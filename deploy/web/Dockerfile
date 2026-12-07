# ThemeTrail web image: React build served by Caddy, which also reverse-proxies
# /api and /health to the API container and obtains HTTPS certificates.
# Build context: repository root.
# docker build -f deploy/web/Dockerfile -t themetrail-web .

FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY index.html vite.config.js ./
COPY public/ public/
COPY src/ src/
# Same-origin API (Caddy proxies /api); never ship the mock API.
ENV VITE_API_BASE_URL= \
    VITE_USE_MOCK_API=false
RUN npm run build

FROM caddy:2-alpine AS runtime
COPY deploy/web/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /app/dist /srv
