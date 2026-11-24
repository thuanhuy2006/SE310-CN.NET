using BookHaven.Web.Models.Catalog;

namespace BookHaven.Web.Data;

public static class DemoEditions
{
    public const string SellerEmail = "tiemsach.cu@bookhaven.local";
    public const string SkuName = "EPUB · Standard Ebooks";
    public const BookFormat Format = BookFormat.Ebook;
    public const string Publisher = "Standard Ebooks";

    public record Edition(string Title, string Author, string Slug, string Cover, string Description, long DemoPrice)
    {
        public string SourceUrl => $"https://standardebooks.org/ebooks/{Slug}";
        public string CoverUrl => $"/covers/{Cover}.webp";
    }

    public record EbookChapter(int Number, string Title, string[] Paragraphs);

    public static IReadOnlyList<Edition> All { get; } =
    [
        new("Pride and Prejudice", "Jane Austen", "jane-austen/pride-and-prejudice", "pride-and-prejudice",
            "Elizabeth Bennet và Darcy phải nhìn lại những định kiến của mình giữa áp lực hôn nhân và địa vị trong xã hội Anh.", 39000),
        new("Frankenstein", "Mary Shelley", "mary-shelley/frankenstein", "frankenstein",
            "Một nhà khoa học tạo ra sinh thể có tri giác rồi bỏ rơi nó. Câu chuyện đặt câu hỏi về trách nhiệm của người sáng tạo.", 42000),
        new("Alice’s Adventures in Wonderland", "Lewis Carroll", "lewis-carroll/alices-adventures-in-wonderland/john-tenniel", "alice",
            "Alice đuổi theo Thỏ Trắng và lạc vào một thế giới đảo lộn mọi quy tắc. Ấn bản có minh họa của John Tenniel.", 35000),
        new("A Christmas Carol", "Charles Dickens", "charles-dickens/a-christmas-carol", "a-christmas-carol",
            "Ba vị khách trong đêm Giáng sinh dẫn Scrooge qua quá khứ, hiện tại và tương lai để ông thấy hậu quả của lối sống ích kỷ.", 32000),
        new("Treasure Island", "Robert Louis Stevenson", "robert-louis-stevenson/treasure-island", "treasure-island",
            "Tấm bản đồ kho báu đưa Jim Hawkins lên tàu cùng những thủy thủ có mục đích riêng, trong đó có Long John Silver.", 39000),
        new("The Picture of Dorian Gray", "Oscar Wilde", "oscar-wilde/the-picture-of-dorian-gray", "dorian-gray",
            "Dorian Gray giữ được vẻ trẻ trung trong khi bức chân dung thay anh hứng chịu dấu vết thời gian và những lựa chọn tàn nhẫn.", 45000),
    ];

    public static IReadOnlyList<EbookChapter> GetChapters(string title, string? author, string? description)
    {
        if (ChaptersByTitle.TryGetValue(title, out var chapters)) return chapters;
        var summary = string.IsNullOrWhiteSpace(description)
            ? $"Ấn phẩm điện tử \"{title}\" được phát hành trên nền tảng BookHaven với định dạng tối ưu cho trải nghiệm đọc trên mọi thiết bị."
            : description;
        var byline = string.IsNullOrWhiteSpace(author) ? "BookHaven" : author;
        return
        [
            new(1, "Chương 1: Lời mở đầu", [
                summary,
                $"Trong những trang đầu tiên của {title}, tác giả {byline} mở ra bối cảnh và những câu hỏi trung tâm dẫn dắt toàn bộ hành trình khám phá phía trước.",
                "Mỗi chi tiết nhỏ đều được sắp đặt cẩn trọng như những mảnh ghép đầu tiên của một bức tranh lớn, mời gọi người đọc chậm lại và lắng nghe nhịp điệu của câu chuyện."
            ]),
            new(2, "Chương 2: Khởi hành", [
                "Khi bức màn đầu tiên khép lại, những chuyển biến bất ngờ bắt đầu xuất hiện, buộc các nhân vật và ý tưởng phải đối diện với thử thách thực sự.",
                "Từ đây, nhịp điệu trở nên sâu sắc hơn: những giả định quen thuộc bị đặt lại câu hỏi, mở ra góc nhìn mới mẻ và giàu cảm xúc."
            ]),
            new(3, "Chương 3: Cao trào và đối thoại", [
                "Ở trung tâm tác phẩm, mọi tuyến nội dung hội tụ. Những mâu thuẫn được đẩy lên đỉnh điểm, làm nổi bật thông điệp cốt lõi mà tác giả gửi gắm.",
                "Đây là chương quan trọng kết nối quá khứ với hiện tại, mang lại sự thấu hiểu trọn vẹn về chiều sâu của tác phẩm."
            ]),
            new(4, "Chương 4: Dư âm và khép lại", [
                $"Khép lại {title}, những dư âm lắng đọng vẫn còn ở lại rất lâu sau trang cuối cùng.",
                "Cảm ơn bạn đã sở hữu ấn bản điện tử bản quyền tại BookHaven. Tiến độ đọc và dấu trang của bạn luôn được lưu giữ trong Tủ sách Ebook."
            ]),
        ];
    }

    private static readonly Dictionary<string, IReadOnlyList<EbookChapter>> ChaptersByTitle = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pride and Prejudice"] =
        [
            new(1, "Chapter I: A Truth Universally Acknowledged", [
                "It is a truth universally acknowledged, that a single man in possession of a good fortune, must be in want of a wife.",
                "However little known the feelings or views of such a man may be on his first entering a neighbourhood, this truth is so well fixed in the minds of the surrounding families, that he is considered the rightful property of some one or other of their daughters.",
                "\"My dear Mr. Bennet,\" said his lady to him one day, \"have you heard that Netherfield Park is let at last?\" Mr. Bennet replied that he had not."
            ]),
            new(2, "Chapter II: Mr. Bennet’s Visit", [
                "Mr. Bennet was among the earliest of those who waited on Mr. Bingley. He had always intended to visit him, though to the last always assuring his wife that he should not go.",
                "The astonishment of the ladies was just what he wished; that of Mrs. Bennet perhaps surpassing the rest; though, when the first tumult of joy was over, she began to declare that it was what she had expected all the while."
            ]),
            new(3, "Chapter III: The Assembly at Meryton", [
                "Not all that Mrs. Bennet, however, with the assistance of her five daughters, could ask on the subject, was sufficient to draw from her husband any satisfactory description of Mr. Bingley.",
                "At the assembly ball, Mr. Bingley was lively and unreserved, while his friend Mr. Darcy soon drew the attention of the room by his fine, tall person, handsome features, and proud reserve."
            ]),
            new(4, "Chapter IV: Jane and Elizabeth", [
                "When Jane and Elizabeth were alone, the former, who had been cautious in her praise of Mr. Bingley before, expressed to her sister just how very much she admired him.",
                "Elizabeth listened with warmth and quiet wit, already sensing how deeply first impressions could shape the fortunes of everyone at Longbourn."
            ]),
        ],
        ["Frankenstein"] =
        [
            new(1, "Letter I: To Mrs. Saville, England", [
                "You will rejoice to hear that no disaster has accompanied the commencement of an enterprise which you have regarded with such evil forebodings.",
                "I arrived here yesterday, and my first task is to assure my dear sister of my welfare and increasing confidence in the success of my undertaking.",
                "I am already far north of London, and as I walk in the streets of Petersburgh, I feel a cold northern breeze play upon my cheeks, which braces my nerves and fills me with delight."
            ]),
            new(2, "Chapter I: Origins in Geneva", [
                "I am by birth a Genevese, and my family is one of the most distinguished of that republic. My ancestors had been for many years counsellors and syndics.",
                "From my earliest years, I was driven by a fervent longing to penetrate the secrets of nature and understand the hidden laws that govern life itself."
            ]),
            new(3, "Chapter V: A Dreary Night of November", [
                "It was on a dreary night of November that I beheld the accomplishment of my toils. With an anxiety that almost amounted to agony, I collected the instruments of life around me.",
                "It was already one in the morning; the rain pattered dismally against the panes, and my candle was nearly burnt out, when, by the glimmer of the half-extinguished light, I saw the dull yellow eye of the creature open."
            ]),
            new(4, "Chapter X: Meeting on the Mer de Glace", [
                "The sea of ice stretched before me beneath towering peaks shrouded in mist. There, across the glacier, approached the figure I had brought into existence.",
                "\"Remember that I am thy creature,\" he spoke, his voice echoing across the frozen valley, demanding both justice and compassion."
            ]),
        ],
        ["Alice’s Adventures in Wonderland"] =
        [
            new(1, "Chapter I: Down the Rabbit-Hole", [
                "Alice was beginning to get very tired of sitting by her sister on the bank, and of having nothing to do: once or twice she had peeped into the book her sister was reading, but it had no pictures or conversations in it.",
                "Suddenly a White Rabbit with pink eyes ran close by her, took a watch out of its waistcoat-pocket, looked at it, and hurried on.",
                "Burning with curiosity, Alice ran across the field after it, and fortunately was just in time to see it pop down a large rabbit-hole under the hedge."
            ]),
            new(2, "Chapter II: The Pool of Tears", [
                "\"Curiouser and curiouser!\" cried Alice (she was so much surprised, that for the moment she quite forgot how to speak good English).",
                "She was now opening out like the largest telescope that ever was, wondering how on earth she would ever find her way into the lovely garden beyond the tiny door."
            ]),
            new(3, "Chapter VII: A Mad Tea-Party", [
                "There was a table set out under a tree in front of the house, and the March Hare and the Hatter were having tea at it: a Dormouse was sitting between them, fast asleep.",
                "\"No room! No room!\" they cried out when they saw Alice coming. \"There’s plenty of room!\" said Alice indignantly, and she sat down in a large arm-chair at one end of the table."
            ]),
            new(4, "Chapter XII: Alice’s Evidence", [
                "\"Who cares for you?\" said Alice, who had grown to her full size by this time. \"You’re nothing but a pack of cards!\"",
                "At this the whole pack rose up into the air and came flying down upon her—and she awoke on the riverbank with her head in her sister’s lap."
            ]),
        ],
        ["A Christmas Carol"] =
        [
            new(1, "Stave I: Marley’s Ghost", [
                "Marley was dead: to begin with. There is no doubt whatever about that. The register of his burial was signed by the clergyman, the clerk, the undertaker, and the chief mourner.",
                "Scrooge signed it: and Scrooge’s name was good upon ’Change, for anything he chose to put his hand to. Old Marley was as dead as a door-nail.",
                "Oh! But he was a tight-fisted hand at the grindstone, Scrooge! Hard and sharp as flint, secret, and self-contained, and solitary as an oyster."
            ]),
            new(2, "Stave II: The First of the Three Spirits", [
                "When Scrooge awoke, it was so dark, that looking out of bed, he could scarcely distinguish the transparent window from the opaque walls of his chamber.",
                "The bell tolled One, and light flashed up in the room upon the instant, revealing the Ghost of Christmas Past."
            ]),
            new(3, "Stave III: The Second of the Three Spirits", [
                "In the glow of a mighty blaze sat a jolly Giant, glorious to see, who bore a glowing torch and bade Scrooge come in and know him better.",
                "Through snowy London streets and into Bob Cratchit’s humble home, Scrooge witnessed warmth and gratitude that wealth alone could never buy."
            ]),
            new(4, "Stave V: The End of It", [
                "Scrooge was better than his word. He did it all, and infinitely more; and to Tiny Tim, who did not die, he was a second father.",
                "And it was always said of him, that he knew how to keep Christmas well, if any man alive possessed the knowledge."
            ]),
        ],
        ["Treasure Island"] =
        [
            new(1, "Chapter I: The Old Sea-Dog at the Admiral Benbow", [
                "Squire Trelawney, Dr. Livesey, and the rest of these gentlemen having asked me to write down the whole particulars about Treasure Island, from the beginning to the end, I take up my pen in the year of grace 17—.",
                "I remember him as if it were yesterday, as he came plodding to the inn door, his sea-chest following behind him in a hand-barrow—a tall, strong, heavy, nut-brown man with a sabre cut across one cheek."
            ]),
            new(2, "Chapter VI: The Captain’s Papers", [
                "We opened the oilskin packet on Dr. Livesey’s table and spread out the map of an island, with latitude and longitude, soundings, names of hills and bays, and three red crosses.",
                "Beside the largest cross, in a neat hand, were written the words: \"Bulk of treasure here.\""
            ]),
            new(3, "Chapter XI: What I Heard in the Apple Barrel", [
                "I had scarcely climbed into the nearly empty apple barrel on deck when I heard the heavy footsteps of Long John Silver and the hushed voices of the crew.",
                "Before I knew it, I had uncovered the mutiny planned for the moment the Hispaniola sighted the island."
            ]),
            new(4, "Chapter XXXIV: And Last", [
                "The bar silver and the arms still lie, for all that I know, where Flint buried them; and certainly they shall lie there for me.",
                "Yet the memory of the surf booming along the coasts of Treasure Island still echoes in my dreams."
            ]),
        ],
        ["The Picture of Dorian Gray"] =
        [
            new(1, "Chapter I: The Studio of Basil Hallward", [
                "The studio was filled with the rich odour of roses, and when the light summer wind stirred amidst the trees of the garden, there came through the open door the heavy scent of the lilac.",
                "In the centre of the room, clamped to an upright easel, stood the full-length portrait of a young man of extraordinary personal beauty, and in front of it sat the artist himself, Basil Hallward."
            ]),
            new(2, "Chapter II: The Wish", [
                "As Dorian Gray looked at the finished portrait, the sense of his own beauty came on him like a revelation, quickly followed by a sharp pang of dread at the thought of growing old.",
                "\"If it were I who was to be always young, and the picture that was to grow old! For that—for that—I would give everything!\""
            ]),
            new(3, "Chapter VIII: The First Shadow", [
                "When Dorian drew back the screen in the cold morning light, he stopped in disbelief: a subtle line of cruelty now curved about the mouth of the painted figure.",
                "The canvas had begun to keep the secret ledger of his soul while his own face remained untouched."
            ]),
            new(4, "Chapter XX: The Final Reckoning", [
                "Determined to destroy the last witness of his past, Dorian unlocked the attic room and lifted the knife against the canvas.",
                "When the servants finally forced the door, they found a magnificent portrait of their master in all the wonder of his youth, and on the floor a withered stranger with a knife in his heart."
            ]),
        ],
    };
}
