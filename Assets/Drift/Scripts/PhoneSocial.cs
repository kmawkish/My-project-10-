using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// Gridline: post your photos, grow a following and take on brand deals.
public class PhoneSocial : MonoBehaviour
{
    [Serializable]
    public class Photo
    {
        public string file;
        public float stars, x, z;
        public bool car, selfie, night, golden, rain;
    }

    [Serializable]
    class Post
    {
        public string file;
        public int likes;
        public long time;
        public float x, z;
    }

    [Serializable]
    class Data
    {
        public int followers = 12, earned, deal = -1;
        public bool unposted;
        public Photo latest = new Photo();
        public List<Post> posts = new List<Post>();
        public long[] dealDone = new long[4];
    }

    struct Deal
    {
        public string brand, brief;
        public int followers, pay, bonus;
        public Func<Photo, bool> met;
    }

    // Made-up brands.
    static readonly Deal[] Deals =
    {
        new Deal { brand = "Kerb Tyres", brief = "Show off your car", followers = 100, pay = 400, bonus = 40, met = p => p.car },
        new Deal { brand = "Nimbus Energy", brief = "A selfie with your ride", followers = 400, pay = 900, bonus = 120, met = p => p.car && p.selfie },
        new Deal { brand = "Saltline Apparel", brief = "Your car at golden hour", followers = 1500, pay = 2000, bonus = 350, met = p => p.car && p.golden },
        new Deal { brand = "Northwind Optics", brief = "Your car in the rain", followers = 5000, pay = 5000, bonus = 900, met = p => p.car && p.rain }
    };
    const double DealCooldownMinutes = 10;

    public PhoneSystem phone;
    public GameObject profilePage, dealsPage;
    public Button app, back, dealsButton, dealsBack, postButton;
    public Text followers, postCount, earned, latestInfo, result;
    public RawImage latest;
    public RawImage[] grid;
    public Text[] gridLikes;
    public Text[] dealText, dealState;
    public Button[] dealButtons;

    const string Key = "phone.social";
    Data data;
    readonly Dictionary<string, Texture2D> pictures = new Dictionary<string, Texture2D>();
    float shownFollowers, refresh;

    void Awake()
    {
        data = JsonUtility.FromJson<Data>(PlayerPrefs.GetString(Key, "")) ?? new Data();
        if (data.dealDone == null || data.dealDone.Length != Deals.Length) data.dealDone = new long[Deals.Length];
        shownFollowers = data.followers;
        app.onClick.AddListener(() => { phone.Page(profilePage, postButton.interactable ? postButton : dealsButton); Refresh(); });
        back.onClick.AddListener(phone.Home);
        dealsButton.onClick.AddListener(() => { phone.Page(dealsPage, dealsBack); Refresh(); });
        dealsBack.onClick.AddListener(() => { phone.Page(profilePage, dealsButton); Refresh(); });
        postButton.onClick.AddListener(Publish);
        for (int i = 0; i < dealButtons.Length; i++)
        {
            int index = i;
            dealButtons[i].onClick.AddListener(() => { data.deal = index; Save(); Refresh(); });
        }
        Refresh();
    }

    void OnDestroy()
    {
        foreach (var t in pictures.Values) Destroy(t);
    }

    public void Added(Photo photo)
    {
        data.latest = photo;
        data.unposted = true;
        result.text = "";
        Save();
        Refresh();
    }

    void Save()
    {
        PlayerPrefs.SetString(Key, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    static long Now => DateTime.UtcNow.Ticks;
    static double SecondsSince(long ticks) => ticks == 0 ? 1e9 : TimeSpan.FromTicks(Now - ticks).TotalSeconds;

    void Publish()
    {
        if (!data.unposted) return;
        var photo = data.latest;
        float stars = photo.stars;
        // The same spot again and again bores people, and so does posting non-stop.
        bool repeat = false;
        for (int i = Mathf.Max(0, data.posts.Count - 3); i < data.posts.Count; i++)
            if (Vector2.Distance(new Vector2(data.posts[i].x, data.posts[i].z), new Vector2(photo.x, photo.z)) < 8f) repeat = true;
        stars = Mathf.Clamp(stars + (repeat ? -1f : 0.5f), 0.5f, 5f);
        double since = data.posts.Count == 0 ? 1e9 : SecondsSince(data.posts[data.posts.Count - 1].time);
        float fresh = Mathf.Clamp((float)(since / 90.0), 0.15f, 1f);

        int likes = Mathf.RoundToInt((20f + data.followers * 0.25f) * stars * UnityEngine.Random.Range(0.8f, 1.2f) * Mathf.Lerp(0.5f, 1f, fresh));
        int gained = Mathf.Max(1, Mathf.RoundToInt(stars * stars * (3f + Mathf.Sqrt(data.followers) * 0.6f) * fresh));
        data.followers += gained;
        data.posts.Add(new Post { file = photo.file, likes = likes, time = Now, x = photo.x, z = photo.z });
        if (data.posts.Count > 30) data.posts.RemoveAt(0);
        data.unposted = false;

        string message = "Posted!  +" + gained.ToString("N0") + " followers";
        if (repeat) message += "\nTry a new spot next time";
        if (data.deal >= 0)
        {
            var deal = Deals[data.deal];
            if (deal.met(photo))
            {
                PlayerPrefs.SetInt("drift.cash", PlayerPrefs.GetInt("drift.cash", phone.hub ? phone.hub.startingCash : 0) + deal.pay);
                data.earned += deal.pay;
                data.followers += deal.bonus;
                data.dealDone[data.deal] = Now;
                data.deal = -1;
                message = deal.brand + " paid you $" + deal.pay.ToString("N0") + "!\n+" + (gained + deal.bonus).ToString("N0") + " followers";
            }
            else message += "\nNot what " + deal.brand + " asked for";
        }
        result.text = message;
        Save();
        Refresh();
    }

    Texture2D Picture(string file)
    {
        if (string.IsNullOrEmpty(file)) return null;
        if (pictures.TryGetValue(file, out var t)) return t;
        var path = Path.Combine(PhoneCamera.Folder, file);
        if (!File.Exists(path)) return null;
        t = new Texture2D(2, 2);
        t.LoadImage(File.ReadAllBytes(path));
        pictures[file] = t;
        return t;
    }

    void Update()
    {
        if (!PhoneSystem.IsOpen || !(profilePage.activeInHierarchy || dealsPage.activeInHierarchy)) return;
        // The follower count ticks up rather than jumping.
        shownFollowers = Mathf.MoveTowards(shownFollowers, data.followers, Mathf.Max(8f, Mathf.Abs(data.followers - shownFollowers)) * Time.unscaledDeltaTime);
        followers.text = Mathf.RoundToInt(shownFollowers).ToString("N0");
        if ((refresh -= Time.unscaledDeltaTime) <= 0f) { refresh = 0.3f; Refresh(); }
    }

    void Refresh()
    {
        followers.text = Mathf.RoundToInt(shownFollowers).ToString("N0");
        postCount.text = data.posts.Count.ToString();
        earned.text = "$" + data.earned.ToString("N0");

        var picture = data.unposted ? Picture(data.latest.file) : null;
        latest.texture = picture;
        latest.color = picture ? Color.white : new Color(1f, 1f, 1f, 0.06f);
        postButton.interactable = picture;
        latestInfo.text = picture ? new string('*', Mathf.Max(1, Mathf.RoundToInt(data.latest.stars))) + "\nReady to post" : "Take a photo\nwith the Camera";

        for (int i = 0; i < grid.Length; i++)
        {
            int index = data.posts.Count - 1 - i;
            var post = index >= 0 ? data.posts[index] : null;
            grid[i].texture = post != null ? Picture(post.file) : null;
            grid[i].color = grid[i].texture ? Color.white : new Color(1f, 1f, 1f, 0.06f);
            // Likes arrive over the first minute.
            gridLikes[i].text = post != null ? Mathf.RoundToInt(post.likes * Mathf.Sqrt(Mathf.Clamp01((float)(SecondsSince(post.time) / 60.0)))).ToString("N0") + " likes" : "";
        }

        for (int i = 0; i < Deals.Length; i++)
        {
            var deal = Deals[i];
            bool locked = data.followers < deal.followers;
            double wait = DealCooldownMinutes * 60 - SecondsSince(data.dealDone[i]);
            dealText[i].text = deal.brand + "   $" + deal.pay.ToString("N0") + "\n" + deal.brief;
            dealState[i].text = locked ? "Needs " + deal.followers.ToString("N0") : data.deal == i ? "Active" : wait > 0 ? "Back in " + Mathf.CeilToInt((float)wait / 60f) + "m" : "Accept";
            dealButtons[i].interactable = !locked && data.deal != i && wait <= 0;
        }
    }
}
