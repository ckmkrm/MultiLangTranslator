using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MultiTranslateApp
{
    public partial class Form1 : Form
    {
        // Birkaç farklı public libretranslate / mirror endpoint
        private readonly string[] endpoints = new string[]
        {
            "https://libretranslate.de/translate",
            "https://libretranslate.com/translate",
            "https://translate.argosopentech.com/translate"
            // Eğer istersen buraya başka bir endpoint ekleyebilirsin
        };

        private readonly Dictionary<string, string> languages = new Dictionary<string, string>()
        {
            {"tr","tr"},
            {"en","en"},
            {"es","es"},
            {"fr","fr"},
            {"de","de"},
            {"it","it"},
            {"ru","ru"},
            {"ja","ja"},
            {"ko","ko"}
        };

        public Form1()
        {
            InitializeComponent();
            // Zorunlu: .NET Framework üzerinde TLS 1.2'yi etkinleştir
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            LoadLangs();
        }

        private void LoadLangs()
        {
            cmbFrom.Items.Clear();
            cmbTo.Items.Clear();
            foreach (var kv in languages)
            {
                cmbFrom.Items.Add(kv.Key);
                cmbTo.Items.Add(kv.Key);
            }

            cmbFrom.SelectedItem = "tr";
            cmbTo.SelectedItem = "en";
        }

        private async void btnTranslate_Click(object sender, EventArgs e)
        {
            await DoTranslateAsync();
        }

        private async Task DoTranslateAsync()
        {
            btnTranslate.Enabled = false;
            txtOutput.Text = "";

            try
            {
                if (cmbFrom.SelectedItem == null || cmbTo.SelectedItem == null)
                {
                    MessageBox.Show("Kaynak ve hedef dili seçin.");
                    return;
                }

                string source = cmbFrom.SelectedItem.ToString();
                string target = cmbTo.SelectedItem.ToString();
                string text = txtInput.Text?.Trim();

                if (string.IsNullOrWhiteSpace(text))
                {
                    MessageBox.Show("Lütfen çevirilecek metni girin.");
                    return;
                }

                // Try endpoints in order until success
                Exception lastEx = null;
                foreach (var ep in endpoints)
                {
                    try
                    {
                        txtOutput.Text = $"Deneme: {ep} (JSON payload)...";
                        var r = await TryTranslateJson(ep, text, source, target);
                        if (r != null)
                        {
                            txtOutput.Text = r;
                            return;
                        }

                        txtOutput.Text = $"JSON denemesi başarısız veya beklenen cevap gelmedi. {ep} (form-encoded) deneniyor...";
                        var r2 = await TryTranslateForm(ep, text, source, target);
                        if (r2 != null)
                        {
                            txtOutput.Text = r2;
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        // devam et diğer endpoint'e geç
                        txtOutput.Text = $"Endpoint {ep} işleminde hata:\r\n{ex.Message}\r\nBir sonraki endpoint deneniyor...";
                        await Task.Delay(500); // kısa bekleme
                    }
                }

                // Eğer buraya geldiyse hiçbir endpoint başarılı olmadı
                string msg = "Tüm endpoint'ler denenip başarısız oldu.";
                if (lastEx != null) msg += "\r\nSon hata: " + lastEx.ToString();
                txtOutput.Text = msg;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Beklenmeyen hata: " + ex.ToString());
            }
            finally
            {
                btnTranslate.Enabled = true;
            }
        }

        private async Task<string?> TryTranslateJson(string endpoint, string text, string source, string target)
        {
            using (var client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add("User-Agent", "MultiTranslateApp/1.0");
                client.DefaultRequestHeaders.Add("Accept", "application/json");

                var payload = new
                {
                    q = text,
                    source = source,
                    target = target,
                    format = "text"
                };

                string json = Newtonsoft.Json.JsonConvert.SerializeObject(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var resp = await client.PostAsync(endpoint, content);
                string body = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                {
                    // Hata döndü — göster
                    throw new Exception($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}\nCevap:\n{body}");
                }

                // Eğer dönen body JSON ise parsede dene
                string trimmed = body?.TrimStart() ?? "";
                if (trimmed.StartsWith("{") || trimmed.StartsWith("["))
                {
                    try
                    {
                        var jobj = JToken.Parse(body);

                        // bazı sunucular doğrudan { translatedText: "..." } döner, bazıları farklı
                        if (jobj.Type == JTokenType.Object && jobj["translatedText"] != null)
                            return jobj["translatedText"].ToString();

                        // Bazı sunucular array döner veya farklı alanlar kullanır
                        // Örn: { "translatedText": "..." } veya [{ "translatedText":"..." }]
                        if (jobj.Type == JTokenType.Array && jobj.HasValues)
                        {
                            var first = jobj[0];
                            if (first != null && first["translatedText"] != null)
                                return first["translatedText"].ToString();
                        }

                        // Eğer burada beklediğimiz alan yoksa raw body'yi döndür
                        return body;
                    }
                    catch (Exception ex)
                    {
                        // Parse edilemedi
                        throw new Exception("JSON parse hatası: " + ex.Message + "\nGövde:\n" + body);
                    }
                }
                else
                {
                    // HTML veya plain text dönmüş
                    throw new Exception("Beklenen JSON gelmedi. Sunucu cevabı:\n" + body);
                }
            }
        }

        private async Task<string?> TryTranslateForm(string endpoint, string text, string source, string target)
        {
            using (var client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add("User-Agent", "MultiTranslateApp/1.0");
                client.DefaultRequestHeaders.Add("Accept", "application/json,text/*");

                var data = new Dictionary<string, string>()
                {
                    {"q", text},
                    {"source", source},
                    {"target", target},
                    {"format", "text"}
                };

                var content = new FormUrlEncodedContent(data);
                var resp = await client.PostAsync(endpoint, content);
                string body = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                {
                    throw new Exception($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}\nCevap:\n{body}");
                }

                string trimmed = body?.TrimStart() ?? "";
                if (trimmed.StartsWith("{") || trimmed.StartsWith("["))
                {
                    try
                    {
                        var jobj = JToken.Parse(body);
                        if (jobj.Type == JTokenType.Object && jobj["translatedText"] != null)
                            return jobj["translatedText"].ToString();

                        if (jobj.Type == JTokenType.Array && jobj.HasValues)
                        {
                            var first = jobj[0];
                            if (first != null && first["translatedText"] != null)
                                return first["translatedText"].ToString();
                        }

                        return body;
                    }
                    catch (Exception ex)
                    {
                        throw new Exception("JSON parse hatası (form denemesi): " + ex.Message + "\nGövde:\n" + body);
                    }
                }
                else
                {
                    // HTML veya plain text dönmüş
                    throw new Exception("Beklenen JSON gelmedi (form denemesi). Sunucu cevabı:\n" + body);
                }
            }
        }

        private void btnSwap_Click(object sender, EventArgs e)
        {
            var tmp = cmbFrom.SelectedItem;
            cmbFrom.SelectedItem = cmbTo.SelectedItem;
            cmbTo.SelectedItem = tmp;
        }

        private void btnClear_Click(object sender, EventArgs e)
        {
            txtInput.Clear();
            txtOutput.Clear();
        }
    }
}
