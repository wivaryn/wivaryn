# Wivaryn 应用

这是一个使用 Wivaryn 在原生窗口中运行 Web 内容的 .NET 应用模板。

## 项目地址

- [GitHub](https://github.com/yanjinhuagood/web-shell)
- [AtomGit](https://atomgit.com/yanjinhua/web-shell)
- [Gitee](https://gitee.com/yanjinhua/web-shell)

## 运行

```powershell
dotnet run
```

## 发布

```powershell
dotnet publish -c Release -o .\publish
```

Windows 需要安装 Microsoft Edge WebView2 Runtime。macOS 和 Linux 需要系统提供对应的 WebView 运行时。

用户点击的 HTTP/HTTPS 链接默认交给系统默认浏览器。需要在当前 WebView 中打开时，可将 `BrowserOptions.OpenExternalLinksInBrowser` 设为 `false`。
