# The Riffover song server in a container (docs/song-server.md):
#   docker build -t riffover-song-server packages/source
#   docker run -d --name riffover-songs -p 8642:8642 -v /path/to/songs:/songs:ro -v riffover-songs:/data riffover-song-server
FROM oven/bun:1.4-alpine
WORKDIR /app
COPY package.json ./
COPY src ./src
ENV RIFFOVER_SONGS=/songs \
    RIFFOVER_DATA=/data \
    PORT=8642
RUN mkdir -p /data && chown bun:bun /data
VOLUME ["/data"]
EXPOSE 8642
USER bun
CMD ["bun", "src/main.ts"]
