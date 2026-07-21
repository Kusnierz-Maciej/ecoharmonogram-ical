# Deployment on Synology NAS

### 1. Load the image

```bash
docker load < ./ecoharmonogram-calendar.tar.gz
```

### 2. Configure

Copy `example.env` to `.env` and set your API keys:

```bash
cp example.env .env
```

### 3. Start

```bash
docker compose -f docker-compose.prod.yml --env-file .env up -d
```

### 4. Logs

```bash
docker logs ecoharmonogram-calendar -f
```

### 5. Update

```bash
docker load < ./ecoharmonogram-calendar.tar.gz
docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate
```
