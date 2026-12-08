# The Node host for the room relay (Fly.io). Node runs the TypeScript directly; only `ws` is installed.
FROM node:26-alpine
WORKDIR /app
ENV NODE_ENV=production
COPY package.json package-lock.json ./
RUN npm ci --omit=dev && npm cache clean --force
COPY src/core ./src/core
COPY src/node ./src/node
USER node
EXPOSE 8787
CMD ["node", "src/node/main.ts"]
