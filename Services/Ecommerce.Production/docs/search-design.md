# Kiến trúc tìm kiếm sản phẩm

Product API tìm theo tên, mã, danh mục, thuộc tính và nhu cầu trên cùng catalog. PostgreSQL giữ dữ liệu gốc. Elasticsearch giữ bản phục vụ tìm kiếm. BGE-M3 chạy trong tiến trình .NET qua ONNX Runtime. Hai luồng dưới đây kết nối với nhau qua alias `products-search`.

## Sơ đồ kiến trúc Product Search

```text
LUỒNG 1 · NẠP CATALOG
PostgreSQL (74 chai trong lần đo)
  │ Products, Categories, Tags, Attributes, SearchSynonyms
  ▼
ElasticsearchSyncService
  ├─ CatalogVocabularyRefresher → từ điển trong RAM cho QueryAnalyzer
  │                               (tên, danh mục, luật, độ phổ biến của từ)
  └─ Mỗi chai → ProductDocument
                 ├─ tên VI/EN, hãng, SKU, SearchText
                 ├─ giá, nồng độ và thuộc tính lọc
                 └─ SemanticText → BGE-M3 (ONNX) → vector 1.024 chiều
                       ↓ ghi document cùng vector
                 Elasticsearch · products-v5 (alias products-search)

LUỒNG 2 · KHI KHÁCH GÕ “sake ăn với hải sản”
QueryAnalyzer + từ điển RAM
  ↓ QueryPlan gồm từ khóa, dòng sản phẩm, danh mục, bộ lọc và trọng số
  ├─ Tìm chữ → BM25 → top 20
  └─ Tìm nghĩa → BGE-M3 mã hóa câu hỏi → kNN → top 20
  ↓ Hai nhánh dùng chung điều kiện giá, nồng độ, vùng, giống nho đã nhận diện
Weighted RRF → cộng trọng số / (60 + hạng) của từng nhánh
  ↓ Kiểm tra dòng sản phẩm → reranker nếu bật → xét danh mục, tên và từ khóa
  ↓ Chọn mức khớp hoặc thử dự phòng khi cần
  ↓ exact → partial → relaxed_filters → related
API → mặc định tối đa 5 chai mỗi trang + matchReason, matchedBy, matchLevel
```

Worker đợi 30 phút sau khi hoàn thành một lượt đồng bộ. Con số 74 chai và 24 luật trong sơ đồ ban đầu là số liệu theo thời điểm. Hai nhánh tìm ứng viên thể hiện hai cách truy xuất. Muốn ghi độ trễ thực tế cần đo cả thời gian tạo embedding câu hỏi và thời gian Elasticsearch xử lý. Reranker là bước tùy chọn, đang tắt theo cấu hình mô tả.

### Đánh giá cho ecommerce

Thiết kế phù hợp với catalog có cả truy vấn chính xác (SKU, tên chai, giới hạn giá) và câu mô tả nhu cầu bằng tiếng Việt hoặc tiếng Anh. Tách việc tạo vector sản phẩm sang luồng nền giúp mỗi lượt tìm chỉ phải mã hóa câu khách gõ. Đổi lại, dữ liệu vừa sửa trong PostgreSQL có thể còn chờ đồng bộ mới xuất hiện trong kết quả.

Điểm yếu đã quan sát nằm ở quyết định trả hàng cho khách. Trong lần đo trên 74 chai, “đặt vé máy bay đi Nhật” vẫn trả 5 chai với nhãn exact. Trước khi coi tính năng đạt chất lượng triển khai, cần đo riêng tỷ lệ trả rỗng cho nhóm ngoài catalog, tỷ lệ vi phạm bộ lọc và thứ hạng chai có bằng chứng phối món. Ví dụ thực tế và cách tính điểm nằm ở mục 3.

## Hành vi sau đợt 1–3 trên local

SKU được tra chính xác. Bộ lọc tách cận trên, cận dưới và phép so sánh nghiêm ngặt. API giữ điều kiện số trong cả gợi ý. Các mô tả về việc tự nới giới hạn số bên dưới là hành vi của bản trước đợt 1.

Khi nạp từ điển, CatalogVocabulary lấy các cụm hai từ từ luật đang hoạt động và các tên loại từ catalog. Trong truy vấn, một từ bên cạnh phải giúp xác định duy nhất cụm cần phục hồi. Từ đơn gõ sai chỉ được sửa khi đủ dài, chưa có trong từ điển và có duy nhất một tên loại gần một phép chỉnh sửa. SKU đi trước bước này. Ví dụ “hải sải” trở thành “hải sản”.

Với kết quả tìm tự do, API có thể trả evidenceExcerpt chứa đoạn nguyên văn từ SearchText bao quanh cụm khớp. Các món viết không dấu thanh như “cua” vẫn phải được đối chiếu đúng chính tả với dữ liệu. Khi hệ thống mở rộng “đồ biển” sang “hải sản”, đoạn trích ghi đúng từ mà catalog sử dụng. Trường này có thể rỗng ở kết quả theo tên, danh mục hoặc kết quả dự phòng.

Chạy eval-api.mjs với URL API rồi thêm --benchmark để đo holdout-v4 trên container đang chạy. Mỗi cấu hình dùng 23 câu, lặp hai lượt sau khởi động. Chạy eval-quality.py --retrievers trong môi trường Python có numpy, onnxruntime và sentencepiece để so riêng BM25, cosine và RRF. Script cần index products-search, model mount ở /model và bộ đáp án ở /eval.

## 1. Chuẩn bị dữ liệu

`ElasticsearchSyncService` đợi 15 giây sau khi khởi động, làm mới từ điển trong RAM rồi đọc sản phẩm và các quan hệ từ PostgreSQL. Với mỗi chai, service dựng `ProductDocument` gồm tên, SKU, danh mục, thông tin tìm kiếm và các trường lọc. BGE-M3 biến `SemanticText` thành vector 1.024 chiều. Service ghi theo lô vào Elasticsearch, dọn tài liệu cũ khi hoàn tất, rồi đợi 30 phút trước lượt tiếp theo. Khi cần thử lại, thời gian đợi là một phút.

Từ điển RAM phục vụ phân tích câu hỏi. Nó kết hợp tên sản phẩm, danh mục, độ phổ biến của từ và luật đang hoạt động trong `SearchSynonyms`. Có thể yêu cầu nạp lại luật bằng action `reload` của `SearchSynonymsController`.

## 2. Xử lý một truy vấn

1. **Hiểu câu hỏi.** `QueryAnalyzer` chuẩn hóa chữ, nhận diện SKU, tra từ điển, nhận diện tên/danh mục/dòng sản phẩm và trích điều kiện. Kết quả là `QueryPlan`. Tên có đủ bằng chứng có thể được ghim.
2. **Tìm ứng viên.** Khi trọng số vector lớn hơn 0, handler tạo vector cho câu hỏi. BM25 và kNN lấy tối đa 20 ứng viên mỗi nhánh theo cấu hình mặc định. Hai nhánh dùng chung các điều kiện đã nhận diện như giá, nồng độ, vùng, giống nho. Khi embedding câu hỏi lỗi và trả vector rỗng, handler còn nhánh từ khóa.
3. **Gộp thứ hạng.** Mỗi danh sách đóng góp `trọng số / (60 + hạng)`, hạng bắt đầu từ 1. Một chai xuất hiện trong nhiều danh sách được cộng các đóng góp. Thành viên danh mục và sản phẩm ghim có thể được bổ sung ngoài hai danh sách ban đầu.
4. **Chọn sản phẩm để hiển thị.** Áp điều kiện dòng sản phẩm, chạy reranker nếu bật, sau đó xét danh mục, tên ghim hoặc số từ khóa khớp. Mặc định trả tối đa 5 chai mỗi trang. API cung cấp `matchReason`, `matchedBy` và `matchLevel` để giao diện giải thích kết quả.

## 3. Theo dấu một chai từ DB tới kết quả

Ví dụ xuyên suốt là Ryusuien Nova Miyama Nishiki. Mô tả gốc của chai ghi “đặc biệt tốt với hải sản và các món dùng sốt kem”. Đây là bằng chứng để người bán kiểm tra câu trả lời khi khách gõ “sake để ăn hải sản”.

### Chai được lưu dưới những dạng nào?

| Dữ liệu | Ai sử dụng? | Tác dụng |
|---|---|---|
| Bản ghi PostgreSQL, khóa ID | Product service | Nơi cập nhật thông tin gốc. ID nối kết quả tìm kiếm về đúng chai. |
| SearchText | Nhánh tìm theo chữ trong Elasticsearch | Ghép tên EN, hãng, vùng, danh mục, tag, thuộc tính và mô tả VI/EN. Từ khóa như “hải sản” có thể khớp ngay trong mô tả. Tên VI, tên EN và hãng cũng có trường riêng để ưu tiên khi xếp hạng. |
| SemanticText | Tokenizer và BGE-M3 | Ghép tên VI/EN, hãng, vùng, danh mục, thuộc tính và mô tả. Code lấy tối đa 600 ký tự mô tả VI và 300 ký tự EN. Tag được đưa vào SearchText; SemanticText được dựng bằng danh sách trường riêng. |
| Vector | Nhánh kNN | 1.024 số đại diện cho SemanticText. Mỗi lần đồng bộ, service có thể sinh lại vector từ nội dung mới. |
| SKU, giá, tồn kho, nồng độ, vùng, giống nho | Nhánh tra mã và bộ lọc | Áp điều kiện chính xác. Ví dụ nồng độ là giá trị số để so giới hạn; giá trị chưa biết cần được phân biệt với 0%. |

### Vì sao dùng các thuật toán này?

1. **Chuẩn hóa và tra từ điển.** Người mua có thể gõ “vang hong” hoặc “vang hồng”. Analyzer chuẩn hóa chữ, xử lý viết tắt, thử phục hồi dấu và tra luật từ catalog. Nó tạo hai chuỗi: LexicalText dùng cho tìm chữ và VectorText dùng cho embedding. Từ phổ biến như “chai” ít giúp nhận diện tên riêng. Bộ luật cũng có thể xác định dòng sản phẩm để câu hỏi về sake không bị lẫn với vang.
2. **Inverted index và BM25.** Hình dung Elasticsearch có mục tra cứu từ “hải sản” xuất hiện trong những tài liệu nào. BM25 chấm các ứng viên dựa trên độ hiếm của từ, số lần xuất hiện và độ dài văn bản. Trường tên được ưu tiên khi khách gõ tên riêng. Fuzzy matching cho phép một số sai lệch chính tả ở từ đủ dài; code dùng AUTO:6,9 để tránh biến âm tiết ngắn thành một từ khác quá dễ dàng.
3. **SentencePiece, embedding và cosine.** Tokenizer đổi chuỗi thành ID của từng mảnh chữ. BGE-M3 chạy bằng ONNX Runtime, lấy biểu diễn token đầu (CLS) và chuẩn hóa L2: chia vector cho độ dài của nó. Cosine đo hai vector cùng hướng đến đâu. Nhờ đó câu khách gõ khác cách viết trong mô tả vẫn có thể tìm ra ứng viên. Cosine cao một mình chưa chứng minh chai hợp hải sản.
4. **kNN và HNSW.** kNN là bài toán lấy k vector gần nhất với vector câu hỏi. HNSW dùng đồ thị láng giềng để tìm gần đúng, giảm chi phí khi catalog tăng. Cấu hình mặc định xét tối đa 100 ứng viên mỗi shard cho nhánh vector và yêu cầu 20 kết quả đưa vào bước gộp. Với catalog nhỏ có thể tính cosine với từng chai để đối chứng.
5. **Weighted Reciprocal Rank Fusion (RRF).** Gộp nhiều danh sách có thang điểm khác nhau bằng vị trí của từng chai. Hạng bắt đầu từ 1. Chai vắng trong một danh sách nhận 0 điểm từ danh sách đó. Ghim tên là quyết định riêng: sản phẩm đã xác định chắc theo tên có thể được đặt trước danh sách xếp bằng điểm.
6. **Gating và fallback.** Gating kiểm tra ứng viên có thuộc danh mục nhận diện được, trùng tên đã ghim hoặc chứa đủ từ khóa quan trọng hay không. Khi dựa vào từ khóa, analyzer yêu cầu ít nhất một nửa số từ khóa chính, làm tròn lên. Nếu thiếu kết quả, code có thể nhận ứng viên khớp một phần hoặc thử lại với điều kiện suy ra từ câu đã được nới. Nhãn phản hồi cho giao diện biết chuyện gì đã xảy ra.

### Tính điểm thử bằng hai chai thật

Trong phép thử riêng trên index BGE-M3 của Phase 2, cùng câu “sake để ăn hải sản”, Ryusuien đứng hạng 9 ở truy vấn chữ trên SemanticText và hạng 42 ở tìm vector. Rokkasen Godanjikomi Junmai đứng hạng 57 và hạng 1 tương ứng. Bảng dưới minh họa công thức trên hai danh sách dài của phép đo:

| Chai | Nếu hai nhánh đều có trọng số 1 | Nếu nhánh chữ có trọng số 3 |
|---|---|---|
| Ryusuien | 1/69 + 1/102 ≈ 0,02430 | 3/69 + 1/102 ≈ 0,05328 |
| Rokkasen | 1/117 + 1/61 ≈ 0,02494 | 3/117 + 1/61 ≈ 0,04203 |

Có một chi tiết khi áp vào API: mỗi nhánh mặc định chỉ gửi top 20. Nếu cắt chính hai danh sách trên ở hạng 20, Ryusuien chỉ nhận đóng góp từ chữ (3/69), Rokkasen chỉ nhận từ vector (1/61). API còn dùng các trường chữ riêng, luật dòng sản phẩm và gating. Vì vậy không thể lấy điểm trong bảng làm điểm API thực tế. Lần kiểm tra API chính trên catalog 74 chai đã trả một chai Ryusuien với nhãn exact.

### Ba con số dễ nhầm

- **1.024** là số chiều vector của mỗi chai và của câu hỏi. ES dùng chúng để tính độ gần.
- **20** là độ rộng danh sách ứng viên của mỗi nhánh tìm kiếm. **5** là giới hạn số chai API hiển thị mỗi trang theo cấu hình mặc định.
- **60** là hằng số trong mẫu số RRF. Nó làm chênh lệch đóng góp giữa hai thứ hạng liền nhau nhỏ hơn. Các trọng số 3, 1 và 0,5 mới quyết định mức ảnh hưởng tương đối của mỗi nhánh.

### Đọc kết quả đo

Ví dụ catalog có 3 chai vang hồng và hệ thống trả 5 chai, trong đó 2 chai đúng. Precision trên 5 chai là 2/5; recall theo tổng số đáp án là 2/3. Nếu chai đúng đầu tiên đứng hạng 2, reciprocal rank của câu là 1/2. MRR là trung bình giá trị đó trên nhiều câu. Script eval-api.mjs chấm theo hợp đồng hiển thị: precision chia cho số chai thực trả; recall@5 chia cho min(5, số đáp án). Với nhóm có hơn 5 đáp án, chỉ số recall của script vì thế khác recall tính trên toàn bộ đáp án.

Kiểm tra cả câu phải có hàng (SKU, tên, nhu cầu, không dấu) và câu ngoài catalog. Một lần đo API cho “đặt vé máy bay đi Nhật” vẫn trả 5 chai với nhãn exact. Đây là ca lỗi để đánh giá nhãn kết quả; điểm vector hoặc HTTP 200 không tự xác nhận sản phẩm phù hợp.

## 4. Luật và ví dụ

| Tình huống | Luật hiện tại | Ví dụ |
|---|---|---|
| SKU | Trọng số chữ/vector/danh mục là **1/0/0**. Tra mã chính xác. | `SK-OZA-041` có thể trả hai chai vì hai sản phẩm có biến thể dùng chung mã. |
| Danh mục đã nhận diện | **3/0,5/3**. Ưu tiên thành viên danh mục; từ điển hỗ trợ cách gõ không dấu. | `vang hong` cần được đối chiếu với danh mục vang hồng. |
| Mặc định | **3/1/0**. BM25 tìm chữ, BGE-M3 bổ sung ứng viên gần nghĩa. | Với `sake để ăn hải sản`, mô tả của Ryusuien Nova Miyama Nishiki có bằng chứng phối món. |
| Điều kiện số | Dùng bộ lọc giá hoặc nồng độ. Bộ lọc do khách chọn và bộ lọc suy ra từ câu được giữ riêng. | Với `chai dưới 5%`, nếu nới giới hạn suy ra từ câu để gợi ý, giao diện phải hiển thị rõ `relaxed_filters`. |

`exact` là kết quả vượt qua các luật khớp hiện tại. `partial` cho biết chỉ một phần từ khóa khớp. `relaxed_filters` cho biết hệ thống đã nới điều kiện suy ra từ câu. `related` dành cho trường hợp thiếu kết quả khớp. Đây là nhãn phản hồi; một truy vấn có thể kết thúc ngay ở lượt đầu. Câu ngoài catalog vẫn cần được kiểm thử, ví dụ “đặt vé máy bay đi Nhật” từng bị gắn nhãn `exact`.

## 5. Chạy và xác minh

Từ thư mục gốc repository, trên PowerShell:

```powershell
./Services/Ecommerce.Production/scripts/download-model.ps1
docker compose config --quiet
docker compose up -d --build productAPI
```

Script tải model và kiểm SHA256. Compose mount thư mục model vào `/app/models`. Cần PostgreSQL có schema đã áp dụng migrations và có dữ liệu sản phẩm, cùng Elasticsearch mà API truy cập được. Reranker mặc định tắt.

Sau lượt sync, kiểm tra alias và số tài liệu có vector. Với bộ dữ liệu thử 74 chai, kỳ vọng 74 ID sản phẩm và 74 vector 1.024 chiều.

```powershell
Invoke-RestMethod 'http://localhost:9200/_cat/aliases/products-search?format=json'
Invoke-RestMethod 'http://localhost:9200/products-search/_count' -Method Post -ContentType application/json -Body '{"query":{"exists":{"field":"vector"}}}'
Invoke-RestMethod 'http://localhost:5247/api/v1/products/search/hyrid-search?keyword=SK-OZA-041'
dotnet test Services/Ecommerce.Production/Production.Tests/Production.Tests.csproj
node Services/Ecommerce.Production/search-eval/eval-api.mjs
```

Đọc **số test thực thi**, điểm theo nhóm và p95. Script dùng holdout-v4 để chấm ngưỡng chất lượng; p95 mục tiêu 300 ms được báo riêng. Khi đổi model hoặc mapping, chuẩn bị index phiên bản mới, kiểm số ID và vector rồi chuyển alias cùng cấu hình model truy vấn. Code khởi tạo hiện có thể chuyển alias trước khi sync đầy đủ; cần kiểm thứ tự này khi triển khai có lưu lượng thực.

## 6. Chỗ đọc code

| Muốn kiểm tra | File |
|---|---|
| Phân tích câu và trọng số | [QueryAnalyzer](../Production.Application/Search/QueryAnalyzer.cs), [QueryPlan](../Production.Application/Search/QueryPlan.cs) |
| Gộp hạng | [RankFusion](../Production.Application/Search/RankFusion.cs) |
| Tìm ứng viên, lọc và chọn kết quả | [ElasticsearchService](../Production.Infrastructure/Services/ElasticsearchService.cs) |
| Điều phối query và trả nhãn | [HyridSearchQueryHandler](../Production.Application/Features/Queries/HyridSearchProduct/HyridSearchQueryHandler.cs) |
| Dựng document và đồng bộ nền | [ProductDocument](../Production.Domain/Entities/ProductDocument.cs), [ElasticsearchSyncService](../Production.Infrastructure/BackgroundServices/ElasticsearchSyncService.cs) |
| Đo trên API đang chạy | [eval-api.mjs](../search-eval/eval-api.mjs) |