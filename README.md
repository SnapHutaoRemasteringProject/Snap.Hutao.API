# Snap.Hutao.API

胡桃重制版的独立公共 API 服务，负责客户端补丁信息、静态资源跳转、官方启动器壁纸、Enka 代理、客户端特征文件等对外接口。

本仓库是从 `Snap.Hutao.Server` 中完全拆分出来的独立项目，不引用服务端的任何项目或程序集，也不与服务端共享配置（两个服务各自使用自己的 `.env`）。

## 目录结构

```
src/Snap.Hutao.API/
├── Snap.Hutao.API.sln
├── docker-compose.yml
├── run.sh
├── .env                 # 本地配置，已忽略
├── .env.example         # 配置模板
└── Snap.Hutao.API/
    ├── Controller/     对外 HTTP 接口
    ├── Core/           通用异步原语、辅助类型与 .env 加载
    ├── Extension/      扩展方法
    ├── Model/          AppDbContext、实体、DTO 与响应模型
    ├── Option/         AppOptions 及配置扩展
    ├── Service/        Yae 元数据等业务服务
    ├── Properties/     启动配置
    ├── wwwroot/        静态页面
    ├── Program.cs      应用入口
    └── Snap.Hutao.API.csproj
```

## 配置（.env）

复制 `src/Snap.Hutao.API/.env.example` 为同目录的 `.env`，填入真实配置。应用启动时会自动查找并加载 `.env`（从当前目录和程序目录逐级向上），无需修改代码。

| 配置项 | 说明 |
|---|---|
| `ConnectionStrings__ApiMysql8` | API 自己的 MySQL 连接串。API 会访问主业务库（与 `Snap.Hutao.Server` 相同的数据库结构），但连接串由本服务单独维护。 |
| `App__JwtRaw` | JWT 签名密钥，必须与签发方保持一致。 |
| `App__StaticRawBaseUrl` | 图片静态资源根地址。 |
| `App__StaticZipBaseUrl` | 压缩包静态资源根地址。 |
| `App__StaticClientBaseUrl` | 客户端特征文件根地址。 |
| `App__StaticMetadataBaseUrl` | 元数据包根地址。 |
| `App__StaticLowRawBaseUrl` | 可选，高质量压缩图片目录，默认为 `StaticRawBaseUrl` 的同级 `low`。 |
| `App__StaticLowZipBaseUrl` | 可选，高质量压缩包目录，默认为 `StaticZipBaseUrl` 的同级 `low_zip`。 |
| `App__StaticSizeUrl` | 可选，静态资源大小清单，默认为 `StaticZipBaseUrl` 父目录下的 `size.json`。 |

真实环境变量的优先级高于 `.env`，因此 Docker/Kubernetes 注入的环境变量会覆盖文件中的值。`.env` 已被 `.gitignore` 忽略，请勿提交。

## 构建与运行

```bash
dotnet build src/Snap.Hutao.API/Snap.Hutao.API.sln
dotnet run --project src/Snap.Hutao.API/Snap.Hutao.API/Snap.Hutao.API.csproj
```

默认监听 `http://localhost:5077`。启动前请确保 `src/Snap.Hutao.API/.env` 已配置完成，并且可以连接到主业务库。

## Docker

```bash
cd src/Snap.Hutao.API
docker compose up -d
```

或手动构建：

```bash
cd src/Snap.Hutao.API
docker build -f Snap.Hutao.API/Dockerfile -t snap-hutao-api .
docker run -d -p 5077:80 --env-file .env snap-hutao-api
```

## 主要接口

| 路由 | 说明 |
|---|---|
| `GET /patch/hutao` | 最新客户端安装包信息 |
| `GET /git-repository/all` | 仓库列表 |
| `GET /static/raw/{category}/{fileName}` | 图片资源 302 |
| `GET /static/zip/{fileName}` | 压缩包资源 302 |
| `GET /static/metadata/**` | 元数据包 302 |
| `GET /static/size` | 静态资源大小清单 |
| `GET /client/{fileName}.json` | 客户端特征文件 |
| `GET /wallpaper/{hoyoplay,bing,today}` | 壁纸 |
| `GET /enka/{uid}` | Enka 数据代理 |
| `GET /mgnt/am-i-banned` | 封禁状态查询（兼容新旧 UID 标识符） |
| `GET /ip`、`GET /ips` | 请求 IP 信息 |

## 静态资源分发

客户端通过 `/static/**` 请求静态资源，服务端按 `x-hutao-quality` 选择变体后返回 302：

| 路由 | 请求头 | 跳转目标 |
|---|---|---|
| `GET /static/zip/{fileName}` | 未携带 / `Original` | `{StaticZipBaseUrl}/{fileName}` |
| `GET /static/zip/{fileName}` | `High` | `{StaticLowZipBaseUrl}/{fileName}`，默认为 `{StaticZipBaseUrl}` 同级的 `low_zip` |
| `GET /static/raw/{category}/{fileName}` | 未携带 / `Original` | `{StaticRawBaseUrl}/{category}/{fileName}` |
| `GET /static/raw/{category}/{fileName}` | `High` | `{StaticLowRawBaseUrl}/{category}/{fileName}`，默认为 `{StaticRawBaseUrl}` 同级的 `low` |
| `GET /static/size` | 无 | 读取 `{StaticSizeUrl}`，默认为 `{StaticZipBaseUrl}` 父目录下的 `size.json` |
| `GET /static/metadata/GenshinMetadata.{lang}.hutaobin` | 无 | `{StaticMetadataBaseUrl}/GenshinMetadata.{lang}.hutaobin` |
| `GET /static/metadata/GenshinMetadata.hutaobin` | 无 | `{StaticMetadataBaseUrl}/GenshinMetadata.hutaobin` |

行为说明：

- 只认 `x-hutao-quality: High`，其他值或缺省都返回原图；也接受 `?quality=High` 便于手工验证。
- 302 响应带 `Vary: x-hutao-quality`，避免中间缓存把一种变体复用给所有请求。
- `x-hutao-archive` 暂未实现（没有精简包体），保留给以后扩展。
- `/static/size` 拉不到清单时返回全 0 并记录 warning，客户端显示 `0 B`。
- `GenshinMetadata.hutaobin`（无 `{lang}` 的合并包）使用独立路由原样跳转。
- 清单由 `StaticResourceBuilder` 生成，手动上传到 `<static-host>/static/size.json`。

## 许可

MIT License。所有源文件保留原有版权头部。
