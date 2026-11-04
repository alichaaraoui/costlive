# Build: docker build web   (served by nginx; /api and /hubs are proxied to API_UPSTREAM)
FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run build

FROM nginx:alpine
# Compose default. On AWS the ALB routes /api and /hubs to the API itself, so API_UPSTREAM is a dead end (spec 08 §10).
ENV API_UPSTREAM=http://api:8080
# M11: OIDC issuer origin for CSP connect-src (empty = dev sign-in only).
ENV AUTH_ORIGIN=""
COPY nginx.conf.template /etc/nginx/templates/default.conf.template
COPY security-headers.conf /etc/nginx/costlive/security-headers.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
