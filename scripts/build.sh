#!/usr/bin/env bash
# 一键发布构建：编译前端静态资源 -> 复制到 backend/wwwroot -> 发布后端到 deploy/app。
# 使用前请确保已安装 .NET 8 SDK 与 Node.js 20+，并把 dotnet 加入 PATH。
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
echo "==> [1/3] 安装前端依赖并构建"
cd "$ROOT/frontend"
npm ci --no-audit --no-fund
npm run build

echo "==> [2/3] 复制前端构建产物到 backend/wwwroot"
rm -rf "$ROOT/backend/wwwroot"
cp -r "$ROOT/frontend/dist" "$ROOT/backend/wwwroot"

echo "==> [3/3] 发布后端（Release）到 deploy/app"
rm -rf "$ROOT/deploy/app"
mkdir -p "$ROOT/deploy"
cd "$ROOT/backend"
dotnet publish -c Release -o "$ROOT/deploy/app"

echo
echo "构建完成：$ROOT/deploy/app"
echo "下一步：cp .env.example .env 并填写数据库连接与 Jwt__Key，然后运行 scripts/start-production.sh"
