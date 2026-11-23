FROM node:22-alpine AS build
WORKDIR /app
COPY package*.json ./
RUN npm ci --no-audit --no-fund
COPY . .
ARG ANGULAR_API_URL=/api
RUN printf "export const environment = { apiUrl: '%s' };\n" "$ANGULAR_API_URL" > src/environments/environment.ts && npm run build
FROM nginx:alpine
COPY --from=build /app/dist/license-manager/browser /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
