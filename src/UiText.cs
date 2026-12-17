using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LinguaJet {
    internal sealed partial class Desktop {
        // Backend messages are independent of the window language. Match
        // complete diagnostics so a file name, path or service reply survives.
        static readonly Dictionary<string,string> Diagnostics = new[]{
            "无法开启跨应用右键朗读，窗口内仍可用。|Right-click reading is available only in this window.|La lecture au clic droit est disponible uniquement dans cette fenêtre.|La lectura con clic derecho solo está disponible en esta ventana.",
            "设置仅在当前会话生效。|Settings apply only to this session.|Ces réglages ne valent que pour cette session.|Los ajustes solo se aplican a esta sesión.",
            "剪贴板忙，请重试。|Clipboard busy. Try again.|Presse-papiers occupé. Réessayez.|Portapapeles ocupado. Inténtalo de nuevo.",
            "Ollama 未响应，可手动填写已安装的模型名称。|Ollama is not responding. Enter the name of an installed model.|Ollama ne répond pas. Saisissez le nom d’un modèle installé.|Ollama no responde. Escribe el nombre de un modelo instalado.",

            "远程地址必须使用 HTTPS，本机可用 HTTP。请勿在地址中填写密钥或参数。|Use HTTPS for remote services. HTTP is allowed locally. Remove keys and parameters from the URL.|Utilisez HTTPS à distance. HTTP est autorisé en local. Retirez les clés et les paramètres de l’URL.|Usa HTTPS para servicios remotos. Se permite HTTP en local. Quita las claves y los parámetros de la URL.",
            "本地模式仅连接本机 Ollama，请选择已下载的本地模型。|Use Ollama on this computer and choose a downloaded model.|Utilisez Ollama sur cet ordinateur et choisissez un modèle téléchargé.|Usa Ollama en este equipo y elige un modelo descargado.",
            "请选择 DeepL 的官方 API 地址。|Choose an official DeepL API URL.|Choisissez une URL officielle de l’API DeepL.|Elige una URL oficial de la API de DeepL.",
            "请在设置中填写 DeepL API 密钥。|Enter your DeepL API key in Settings.|Saisissez votre clé API DeepL dans Réglages.|Introduce tu clave de API de DeepL en Ajustes.",
            "未知的翻译服务。|Unknown translation provider.|Service de traduction inconnu.|Servicio de traducción desconocido.",
            "请输入模型名。|Enter a model name.|Saisissez un nom de modèle.|Escribe el nombre del modelo.",
            "请选用不同的源语言和目标语言。|Choose different source and target languages.|Choisissez deux langues différentes.|Elige idiomas de origen y destino distintos.",
            "服务返回了未完成的译文，请缩短输入或调整模型。|Incomplete translation. Shorten the text or adjust the model.|Traduction incomplète. Raccourcissez le texte ou ajustez le modèle.|Traducción incompleta. Acorta el texto o ajusta el modelo.",
            "服务返回重定向或非预期状态。|The service returned a redirect or unexpected status.|Le service a renvoyé une redirection ou un état inattendu.|El servicio devolvió una redirección o un estado inesperado.",
            "没有收到译文。|No translation received.|Aucune traduction reçue.|No se recibió ninguna traducción.",
            "Ollama 未能完成翻译，请确认模型可用。|Ollama could not translate. Check that the model is available.|Échec de la traduction par Ollama. Vérifiez la disponibilité du modèle.|Ollama no pudo traducir. Comprueba que el modelo esté disponible.",
            "译文被模型截断。请分段重试。|The model cut the translation short. Try smaller sections.|Le modèle a tronqué la traduction. Essayez des passages plus courts.|El modelo truncó la traducción. Prueba con fragmentos más cortos.",
            "模型未返回译文。|The model returned no translation.|Le modèle n’a fourni aucune traduction.|El modelo no devolvió ninguna traducción.",
            "译文传输中断，请重试。|Translation interrupted. Try again.|Traduction interrompue. Réessayez.|Traducción interrumpida. Inténtalo de nuevo.",
            "无法连接本机 Ollama，请确认服务正在运行。|Cannot connect to Ollama. Check that it is running locally.|Connexion à Ollama impossible. Vérifiez qu’il fonctionne en local.|No se pudo conectar a Ollama. Comprueba que se esté ejecutando en este equipo.",
            "服务连接失败或超时，请检查 API 地址和网络。|Connection failed or timed out. Check the API URL and network.|Échec ou délai de connexion dépassé. Vérifiez l’URL de l’API et le réseau.|Error de conexión o tiempo de espera agotado. Revisa la URL de la API y la red.",
            "请先输入原文。|Enter text to translate.|Saisissez le texte à traduire.|Introduce el texto que quieras traducir.",
            "请将原文分为每篇 20 万字符以内。|Split the text into sections of up to 200,000 characters.|Divisez le texte en parties de 200 000 caractères maximum.|Divide el texto en partes de hasta 200 000 caracteres.",

            "此方向未配置极速模型，请切换到本地大模型。|No fast model for this language pair. Switch to a local language model.|Aucun modèle rapide pour ces langues. Passez à un modèle de langue local.|No hay un modelo rápido para estos idiomas. Usa un modelo de lenguaje local.",
            "极速进程已退出。请检查 NVIDIA 驱动、CUDA 12 运行库与本地模型。|Fast mode stopped. Check the NVIDIA driver, CUDA 12 runtime and local model.|Le mode rapide s’est arrêté. Vérifiez le pilote NVIDIA, les bibliothèques CUDA 12 et le modèle local.|El modo rápido se detuvo. Revisa el controlador de NVIDIA, las bibliotecas de CUDA 12 y el modelo local.",
            "译文不完整，已停止。请缩短单句或关闭极速模式重试。|Incomplete translation. Shorten long sentences or turn off fast mode.|Traduction incomplète. Raccourcissez les phrases ou désactivez le mode rapide.|Traducción incompleta. Acorta las frases o desactiva el modo rápido.",
            "请关闭极速模式后重试。|Turn off fast mode and try again.|Désactivez le mode rapide et réessayez.|Desactiva el modo rápido e inténtalo de nuevo.",
            "响应超时，请重试。|Request timed out. Try again.|Délai de réponse dépassé. Réessayez.|Se agotó el tiempo de espera. Inténtalo de nuevo.",

            "请选择 PCM WAV 音频。|Choose a PCM WAV file.|Choisissez un fichier WAV PCM.|Elige un archivo WAV PCM.",
            "已暂停朗读|Reading paused|Lecture en pause|Lectura en pausa",
            "正在朗读|Reading aloud|Lecture en cours|Leyendo en voz alta",
            "朗读完成|Reading complete|Lecture terminée|Lectura finalizada",
            "自定义语音服务不可用，请检查设置。|Personal voice unavailable. Check Settings.|Voix personnalisée indisponible. Vérifiez les réglages.|Voz personalizada no disponible. Revisa los ajustes.",
            "eSpeak NG 校验失败，请按文档重新解包 1.52.0 版。|eSpeak NG verification failed. Follow the guide to extract version 1.52.0 again.|Échec de la vérification d’eSpeak NG. Suivez le guide pour extraire à nouveau la version 1.52.0.|Falló la verificación de eSpeak NG. Sigue la guía para volver a extraer la versión 1.52.0.",
            "语音包未返回音频|The voice pack returned no audio.|Le module vocal n’a produit aucun son.|El paquete de voz no produjo audio.",
            "请检查本地 eSpeak NG 语音包。|Check the local eSpeak NG voice pack.|Vérifiez le module vocal eSpeak NG local.|Revisa el paquete de voz local de eSpeak NG.",
            "请先输入或选中文字。|Enter or select text first.|Saisissez ou sélectionnez du texte.|Escribe o selecciona un texto.",
            "正在准备朗读…|Preparing to read…|Préparation de la lecture…|Preparando la lectura…",
            "已停止朗读|Reading stopped|Lecture arrêtée|Lectura detenida",
            "正在结束听写…|Finishing dictation…|Fin de la dictée en cours…|Finalizando el dictado…",
            "正在准备本地听写…|Preparing local dictation…|Préparation de la dictée locale…|Preparando el dictado local…",
            "未安装听写引擎，请在 Windows 语言设置中添加对应的语音识别包。|Add a speech recognition pack in Windows language settings.|Ajoutez un module de reconnaissance vocale dans les paramètres de langue de Windows.|Añade un paquete de reconocimiento de voz en la configuración de idioma de Windows.",
            "没有听清，请重试。|Couldn’t hear you clearly. Try again.|Voix mal entendue. Réessayez.|No se oyó con claridad. Inténtalo de nuevo.",
            "听写完成，请核对原文。|Dictation complete. Review the text.|Dictée terminée. Vérifiez le texte.|Dictado finalizado. Revisa el texto.",
            "已停止听写|Dictation stopped|Dictée arrêtée|Dictado detenido",
            "已到听写时限，请分成短句。|Dictation timed out. Try shorter sentences.|Durée de dictée dépassée. Essayez des phrases plus courtes.|Se agotó el tiempo de dictado. Prueba con frases más cortas.",
            "已停止语音|Audio stopped|Audio arrêté|Audio detenido"
        }.ToDictionary(row=>row.Substring(0,row.IndexOf('|')),StringComparer.Ordinal);

        const string SpokenLanguage=@"(中文|英语|法语|西班牙语|[a-z]{2})";
        string SpokenName(string language){
            switch(language){
                case "中文": return L("中文|Chinese|chinois|chino");
                case "英语": return L("英语|English|anglais|inglés");
                case "法语": return L("法语|French|français|francés");
                case "西班牙语": return L("西班牙语|Spanish|espagnol|español");
                case "de": return L("德语|German|allemand|alemán");
                case "ja": return L("日语|Japanese|japonais|japonés");
                case "ko": return L("韩语|Korean|coréen|coreano");
                case "it": return L("意大利语|Italian|italien|italiano");
                case "pt": return L("葡萄牙语|Portuguese|portugais|portugués");
                case "ru": return L("俄语|Russian|russe|ruso");
                default: return language;
            }
        }

        string Localized(string message){
            // Revision errors originate in English. Other diagnostics originate
            // in Chinese and existing translations must pass through unchanged.
            if(message=="Text too long.")return L("原文过长。|Text too long.|Texte trop long.|Texto demasiado largo.");
            if(message=="Incomplete translation.")return L("译文不完整。|Incomplete translation.|Traduction incomplète.|Traducción incompleta.");
            if(options.Language==0 || String.IsNullOrEmpty(message))return message;
            string terms;
            if(Diagnostics.TryGetValue(message,out terms))return L(terms);

            var m=Regex.Match(message,@"\A服务返回 HTTP ([0-9]{3})，请检查地址、模型、密钥或额度。\z");
            if(m.Success)return "HTTP "+m.Groups[1].Value+L("，请检查地址、模型、密钥或额度。| · Check the URL, model, API key and quota.| · Vérifiez l’URL, le modèle, la clé API et le quota.| · Revisa la URL, el modelo, la clave de API y la cuota.");
            m=Regex.Match(message,@"\A正在朗读 · "+SpokenLanguage+@"( · (?:WAV|eSpeak NG))?\z");
            if(m.Success)return L(Diagnostics["正在朗读"])+" · "+SpokenName(m.Groups[1].Value)+m.Groups[2].Value;
            m=Regex.Match(message,@"\A正在听写 · "+SpokenLanguage+@"，停顿后自动结束\z");
            if(m.Success)return String.Format(L("正在听写 · {0}，停顿后自动结束|Dictating in {0} · Pause to finish|Dictée en {0} · Faites une pause pour terminer|Dictado en {0} · Haz una pausa para terminar"),SpokenName(m.Groups[1].Value));
            m=Regex.Match(message,@"\A未安装"+SpokenLanguage+@"朗读声音，请在 Windows 语言设置中添加对应的文本转语音包。\z");
            if(m.Success)return String.Format(L("请在 Windows 中添加{0}语音包。|Add a text-to-speech voice for {0} in Windows language settings.|Ajoutez une voix de synthèse en {0} dans les paramètres de langue de Windows.|Añade una voz de lectura en {0} en la configuración de idioma de Windows."),SpokenName(m.Groups[1].Value));
            m=Regex.Match(message,@"\A未安装"+SpokenLanguage+@"听写引擎，请在 Windows 语言设置中添加对应的语音识别包。\z");
            if(m.Success)return String.Format(L("请在 Windows 中添加{0}语音识别包。|Add speech recognition for {0} in Windows language settings.|Ajoutez la reconnaissance vocale en {0} dans les paramètres de langue de Windows.|Añade el reconocimiento de voz en {0} en la configuración de idioma de Windows."),SpokenName(m.Groups[1].Value));

            // Keep unknown OS exception details verbatim, including file names
            // and any characters that would otherwise be parsed by L().
            const string audio="语音服务不可用，请检查音频设备及语音包。 ";
            const string reading="朗读出错，请检查输出设备。 ";
            const string mic="听写出错，请检查麦克风。 ";
            if(message.StartsWith(audio,StringComparison.Ordinal))
                return L("语音服务不可用，请检查音频设备及语音包。 |Speech unavailable. Check the audio device and voice pack. |Service vocal indisponible. Vérifiez le périphérique audio et le module vocal. |Voz no disponible. Revisa el dispositivo de audio y el paquete de voz. ")+AudioDetail(message.Substring(audio.Length));
            if(message.StartsWith(reading,StringComparison.Ordinal))
                return L("朗读出错，请检查输出设备。 |Reading failed. Check the output device. |Échec de la lecture. Vérifiez la sortie audio. |Error de lectura. Revisa el dispositivo de salida. ")+AudioDetail(message.Substring(reading.Length));
            if(message.StartsWith(mic,StringComparison.Ordinal))
                return L("听写出错，请检查麦克风。 |Dictation failed. Check the microphone. |Échec de la dictée. Vérifiez le microphone. |Error de dictado. Revisa el micrófono. ")+message.Substring(mic.Length);
            return AudioDetail(message);
        }

        string AudioDetail(string detail){
            if(detail=="请选择 PCM WAV 音频。" || detail=="语音包未返回音频")return L(Diagnostics[detail]);
            var m=Regex.Match(detail,@"\A无法播放音频 \((-?[0-9]{1,10})\)\z");
            return m.Success?L("无法播放音频|Cannot play audio|Lecture audio impossible|No se puede reproducir el audio")+" ("+m.Groups[1].Value+")":detail;
        }
    }
}
