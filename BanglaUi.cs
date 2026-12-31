using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace CloudCoreMediaPlayer;

internal static class BanglaUi
{
    private static readonly Dictionary<string,string> Labels = new()
    {
        ["Media studio"]="মিডিয়া স্টুডিও", ["Network & devices"]="নেটওয়ার্ক ও ডিভাইস",
        ["Appearance"]="সাজসজ্জা", ["System & privacy"]="সিস্টেম ও গোপনীয়তা",
        ["Continue watching"]="আবার দেখা শুরু করুন", ["Screenshot gallery"]="স্ক্রিনশট গ্যালারি",
        ["Private mode"]="প্রাইভেট মোড", ["Protected library"]="সুরক্ষিত লাইব্রেরি", ["Low memory mode"]="কম মেমোরি ব্যবহার",
        ["Download updates in background"]="ব্যাকগ্রাউন্ডে আপডেট ডাউনলোড করুন", ["Recover interrupted playback"]="বন্ধ হয়ে যাওয়া প্লেব্যাক ফেরান",
        ["Roll back to previous version"]="আগের সংস্করণে ফিরুন", ["Skip intro & outro"]="শুরু ও শেষের অংশ বাদ দিন",
        ["Trim or convert video"]="ভিডিও কাটুন বা ফরম্যাট বদলান", ["Trim or convert audio"]="অডিও কাটুন বা ফরম্যাট বদলান",
        ["Extract MP3"]="MP3 তৈরি করুন", ["Recover damaged video"]="ক্ষতিগ্রস্ত ভিডিও উদ্ধার করুন",
        ["Edit MP3 tags"]="MP3 ট্যাগ সম্পাদনা", ["Find duplicate songs"]="একই গানের কপি খুঁজুন", ["Find album art"]="অ্যালবাম কভার খুঁজুন",
        ["Live sound effects"]="সাউন্ড ইফেক্ট", ["Automatic volume normalization"]="স্বয়ংক্রিয় ভলিউম নিয়ন্ত্রণ",
        ["Favorite this song"]="পছন্দের গান", ["Audio visualizer"]="অডিও ভিজুয়ালাইজার",
        ["Choose wallpaper"]="ওয়ালপেপার বাছুন", ["Transparent window"]="স্বচ্ছ উইন্ডো", ["Skin store"]="স্কিন স্টোর",
        ["Scheduled recordings"]="নির্ধারিত সময়ে রেকর্ডিং", ["Backup stream"]="বিকল্প স্ট্রিম",
        ["Live TV quality monitor"]="লাইভ টিভির মান দেখুন", ["Pause and rewind live TV"]="লাইভ টিভি থামান ও পেছনে নিন",
        ["Styled subtitles"]="সাবটাইটেল খুলুন", ["Second subtitles"]="দ্বিতীয় সাবটাইটেল",
        ["Find subtitles online"]="অনলাইনে সাবটাইটেল খুঁজুন", ["Transcribe locally"]="কম্পিউটারে সাবটাইটেল তৈরি করুন",
        ["Translate to Bangla"]="বাংলায় অনুবাদ করুন", ["Export subtitles as SRT"]="SRT হিসেবে সেভ করুন",
        ["Export second subtitles as SRT"]="দ্বিতীয় সাবটাইটেল SRT হিসেবে সেভ করুন", ["Remove second subtitles"]="দ্বিতীয় সাবটাইটেল সরান",
        ["Clear styled subtitles"]="সাবটাইটেল সরান", ["Subtitle style and language"]="সাবটাইটেলের ধরন ও ভাষা",
        ["Song transitions"]="গান পরিবর্তন", ["Sleep timer"]="স্লিপ টাইমার", ["Off"]="বন্ধ", ["Standard"]="সাধারণ",
        ["Gapless (preload)"]="বিরতিহীন (প্রিলোড)", ["Software updates"]="সফটওয়্যার আপডেট",
        ["Download update"]="আপডেট ডাউনলোড করুন", ["Install update"]="আপডেট ইনস্টল করুন",
        ["Import…"]="ইমপোর্ট…", ["Export…"]="এক্সপোর্ট…", ["Save theme"]="থিম সেভ করুন",
        ["Settings"]="সেটিংস", ["Preferences"]="পছন্দসমূহ", ["About"]="পরিচিতি", ["Tools"]="টুলস",
        ["Drop video, audio or a playlist here"]="ভিডিও, অডিও বা প্লেলিস্ট এখানে টেনে আনুন",
        ["Open files"]="ফাইল খুলুন", ["Open"]="খুলুন", ["Open media"]="মিডিয়া খুলুন", ["Open stream"]="স্ট্রিম খুলুন",
        ["Recent files"]="সাম্প্রতিক ফাইল", ["Add folder"]="ফোল্ডার যোগ করুন", ["Play"]="চালান",
        ["Clear history"]="ইতিহাস মুছুন", ["No recent files"]="কোনো সাম্প্রতিক ফাইল নেই",
        ["Restore"]="ফিরিয়ে আনুন", ["Exit"]="প্রস্থান", ["Cancel"]="বাতিল", ["Save"]="সেভ করুন",
        ["Minimize"]="ছোট করুন", ["Maximize"]="বড় করুন", ["Close"]="বন্ধ করুন", ["General"]="সাধারণ",
        ["Playlist"]="প্লেলিস্ট", ["Playlist (Ctrl+L)"]="প্লেলিস্ট (Ctrl+L)", ["Add files to start a playlist"]="প্লেলিস্টে ফাইল যোগ করুন",
        ["Add files to playlist"]="প্লেলিস্টে ফাইল যোগ করুন", ["Hide playlist"]="প্লেলিস্ট লুকান", ["Shuffle"]="এলোমেলোভাবে চালান",
        ["Play / pause"]="চালান / বিরতি", ["Stop"]="থামান", ["Mute"]="শব্দ বন্ধ", ["Full screen"]="ফুল স্ক্রিন",
        ["Seek forward"]="এগিয়ে নিন", ["Seek back"]="পিছিয়ে নিন", ["Previous"]="আগেরটি", ["Next"]="পরেরটি",
        ["Volume up"]="শব্দ বাড়ান", ["Volume down"]="শব্দ কমান", ["Volume (mouse wheel)"]="ভলিউম (মাউসের চাকা)",
        ["Snapshot"]="ছবি তুলুন", ["Playback speed"]="প্লেব্যাকের গতি", ["Subtitles"]="সাবটাইটেল",
        ["Stop playback"]="প্লেব্যাক থামান", ["Hardware decoding"]="হার্ডওয়্যার ডিকোডিং",
        ["Clear resume history"]="প্লেব্যাকের ইতিহাস মুছুন", ["About CC Player"]="CC Player পরিচিতি",
        ["Original aspect ratio"]="আসল অনুপাত", ["Video tools"]="ভিডিও টুলস", ["Music tools"]="মিউজিক টুলস",
        ["Live TV"]="লাইভ টিভি", ["Subtitle tools"]="সাবটাইটেল টুলস", ["More options"]="আরও অপশন",
        ["Music library"]="গানের লাইব্রেরি", ["Lyrics & spectrum"]="গানের কথা ও স্পেকট্রাম",
        ["Mini player"]="মিনি প্লেয়ার", ["Equalizer & presets"]="ইকুয়ালাইজার ও প্রিসেট",
        ["Allow volume up to 200%"]="ভলিউম ২০০% পর্যন্ত বাড়ান", ["Channels and TV guide"]="চ্যানেল ও টিভি গাইড",
        ["Previous channel    ←"]="আগের চ্যানেল    ←", ["Next channel    →"]="পরের চ্যানেল    →",
        ["Record channel"]="চ্যানেল রেকর্ড করুন", ["Stop recording"]="রেকর্ড বন্ধ করুন",
        ["Always on top"]="সব সময় উপরে রাখুন", ["Restore full player"]="মূল প্লেয়ারে ফিরুন",
        ["Picture in picture"]="ছোট উইন্ডোতে দেখুন", ["Zoom and color"]="জুম ও রং", ["Next frame"]="পরবর্তী ফ্রেম",
        ["Set loop start A"]="লুপের শুরু নির্ধারণ করুন", ["Clear A–B loop"]="লুপ বন্ধ করুন", ["Bookmarks"]="বুকমার্ক",
        ["Media properties"]="মিডিয়ার তথ্য", ["Add audio file"]="অডিও ফাইল যোগ করুন", ["Load subtitle file"]="সাবটাইটেল খুলুন",
        ["Earlier by 100 ms"]="১০০ মিলিসেকেন্ড এগিয়ে নিন", ["Later by 100 ms"]="১০০ মিলিসেকেন্ড পিছিয়ে নিন",
        ["Skin editor"]="স্কিন এডিটর", ["Skins"]="স্কিন", ["File associations"]="ফাইলের ধরন",
        ["Video player"]="ভিডিও প্লেয়ার", ["Audio player"]="অডিও প্লেয়ার", ["Save skins"]="স্কিন সেভ করুন",
        ["When empty"]="খালি অবস্থায়", ["Open Windows Default apps"]="Windows Default apps খুলুন",
        ["Make CC Player your default"]="CC Player ডিফল্ট করুন", ["Interface language"]="ইন্টারফেসের ভাষা",
        ["Play the next video in the same folder"]="একই ফোল্ডারের পরের ভিডিও চালান",
        ["Restore the last local playlist"]="আগের স্থানীয় প্লেলিস্ট ফিরিয়ে আনুন",
        ["Remember volume and mute"]="ভলিউম ও মিউট মনে রাখুন", ["Save recent files and resume positions"]="সাম্প্রতিক ফাইল ও শেষ অবস্থান মনে রাখুন",
        ["Minimize to the system tray"]="মিনিমাইজ করলে সিস্টেম ট্রেতে রাখুন",
        ["Check GitHub for updates once a day on startup"]="চালু হওয়ার সময় দিনে একবার GitHub-এ আপডেট খুঁজুন",
        ["Update notifications never install an update automatically."]="নোটিফিকেশন পেলে নিজে আপডেট ইনস্টল করতে হবে।",
        ["Include pre-releases"]="প্রি-রিলিজও দেখুন", ["Check for updates"]="আপডেট খুঁজুন", ["Update available"]="আপডেট আছে",
        ["Shortcuts"]="শর্টকাট", ["Player shortcuts"]="প্লেয়ারের শর্টকাট", ["AI and services"]="এআই ও সেবা",
        ["Select a shortcut and press its new key combination."]="একটি শর্টকাট বেছে নিয়ে নতুন কী চাপুন।",
        ["Restore default shortcuts"]="আগের শর্টকাট ফিরিয়ে আনুন", ["Preferred audio language"]="অডিওর পছন্দের ভাষা",
        ["Preferred subtitle language"]="সাবটাইটেলের পছন্দের ভাষা", ["Encoding for text subtitles"]="সাবটাইটেলের এনকোডিং",
        ["Font"]="ফন্ট", ["Text color"]="লেখার রং", ["Font size"]="ফন্টের আকার", ["Distance from bottom (%)"]="নিচ থেকে দূরত্ব (%)",
        ["Local transcription"]="কম্পিউটারে সাবটাইটেল তৈরি", ["Browse"]="খুঁজুন",
        ["LibreTranslate endpoint for Bengali translation"]="বাংলা অনুবাদের জন্য LibreTranslate ঠিকানা",
        ["Subtitle search index URL (JSON)"]="সাবটাইটেল সার্চ ইনডেক্সের ঠিকানা (JSON)"
    };

    internal static string Text(string label)
    {
        if (label.EndsWith('…')) return Labels.GetValueOrDefault(label[..^1],label[..^1])+"…";
        return Labels.GetValueOrDefault(label,label);
    }

    private static readonly DependencyProperty Source = DependencyProperty.RegisterAttached(
        "OriginalLabel",typeof(string),typeof(BanglaUi));
    internal static void Apply(Window root,bool bangla)
    {
        void Translate(DependencyObject element,DependencyProperty property)
        {
            if (BindingOperations.IsDataBound(element,property) || element.GetValue(property) is not string value) return;
            if (element.GetValue(Source) is string saved && Text(saved)==value) value=saved;
            if (!Labels.TryGetValue(value,out var translated)) return;
            element.SetValue(Source,value);
            element.SetCurrentValue(property,bangla ? translated : value);
        }
        void Visit(DependencyObject element)
        {
            if (element is ComboBox or TextBox or Canvas or Viewbox ||
                element is ListBox && root is not PreferencesWindow) return;
            if (element is TextBlock block && block.Name is not ("AudioTitle" or "NowTitle" or "Status" or "Summary"))
                Translate(block,TextBlock.TextProperty);
            else if (element is ContentControl control && control.Content is string)
                Translate(control,ContentControl.ContentProperty);
            else if (element is FrameworkElement {ToolTip:string}) Translate(element,FrameworkElement.ToolTipProperty);
            foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>().ToArray())
                Visit(child);
        }
        Visit(root);
    }
}
