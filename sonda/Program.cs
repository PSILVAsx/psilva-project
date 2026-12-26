using Microsoft.Web.WebView2.Core; using Microsoft.Web.WebView2.WinForms;
class P { [STAThread] static void Main() {
 var f=new Form{Width=600,Height=400}; var w=new WebView2{Dock=DockStyle.Fill}; f.Controls.Add(w);
 f.Shown+=async (_,_)=>{ try {
  await w.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null,Path.GetFullPath("wv"),new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required")));
  Console.WriteLine("runtime "+w.CoreWebView2.Environment.BrowserVersionString);
  w.CoreWebView2.SetVirtualHostNameToFolderMapping("sonda.local",Path.GetFullPath("pagina"),CoreWebView2HostResourceAccessKind.Allow);
  w.CoreWebView2.Navigate("https://sonda.local/i.html");
  for(int i=0;i<25;i++){ await Task.Delay(1000); var t=await w.CoreWebView2.ExecuteScriptAsync("document.title+' | '+document.body.innerText"); if(i==5||i==24||t.Contains("FIM")){Console.WriteLine("WEBVIEW "+t); if(i>5)break;} }
 } catch(Exception e){Console.WriteLine(e);} Application.Exit(); };
 Application.Run(f);
}}
