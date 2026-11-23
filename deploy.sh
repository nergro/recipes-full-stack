#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"

git pull --ff-only
mkdir -p data
docker compose up -d --build
docker image prune -f

docker compose ps
