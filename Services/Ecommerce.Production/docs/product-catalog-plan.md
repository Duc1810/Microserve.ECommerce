# Plan: dữ liệu sản phẩm thật để thử search

Mục tiêu: nạp 45 sản phẩm thật (VI + EN) từ tasuplus.vn vào Product service, đủ thông tin để chạy và đo search từ khóa + vector. Không dựng lại cả hệ thống: chỉ thêm những bảng search cần.

## 1. Sơ đồ

```
Brands ──────────┐
Categories (cây) ┼─n-n─► Products ──1-n── ProductVariants   (dung tích / giá / tồn)
Tags ────────────┘          │      ──1-n── ProductImages
                            └──1-n── ProductAttributeValues ──► Attributes
```

9 bảng: sửa `Products`, thêm 8 bảng (tính cả 2 bảng nối ProductCategories, ProductTags).

## 2. Các bảng

| Bảng | Cột chính | Search dùng để |
|---|---|---|
| **Products** (sửa) | Giữ cột cũ (Name, Description, Price, Quantity, Category, ImageFile, IsDeleted). Thêm Slug (unique), NameVi, NameEn, DescriptionVi, DescriptionEn, BrandId | Văn bản chính cho BM25 và embedding, 2 ngôn ngữ |
| **Brands** | Id, Slug, NameVi, NameEn, Region | Tìm theo nhà rượu, theo vùng ("sake Niigata") |
| **Categories** | Id, ParentId, Slug, NameVi, NameEn | Lọc theo phân hạng (Junmai Daiginjo…) |
| **ProductCategories** | ProductId, CategoryId | |
| **Tags** | Id, Group, Slug, NameVi, NameEn | "Vị ngọt", "Quà tặng", "Uống ấm": giúp hiểu ý khách |
| **ProductTags** | ProductId, TagId | |
| **ProductVariants** | Id, ProductId, Sku (unique), NameVi, NameEn ("720ml"), Price, Stock | Lọc theo giá đúng từng dung tích |
| **ProductImages** | Id, ProductId, Url, SortOrder | Hiển thị kết quả |
| **Attributes** | Id, Code, NameVi, NameEn, DataType (number / text / scale), Unit | Định nghĩa thuộc tính: độ cồn, độ mài gạo, độ ngọt… |
| **ProductAttributeValues** | ProductId, AttributeId, NumberValue, TextVi, TextEn | Lọc "dưới 12 độ", "độ ngọt >= 4" |

Giữ `Products.Price` (giá rẻ nhất) và `Products.Quantity` (tổng tồn) để Cart, Order, gRPC không vỡ. Dữ liệu giả cũ giữ nguyên.

## 3. Không làm trong plan này

ProductSeo, Promotions, CustomerFavorites, Options/OptionValues, ProductStock riêng, SaleTypes, ProductStatuses, trừ kho theo biến thể.

## 4. Các bước

| Bước | Việc | Xong khi |
|---|---|---|
| 1 | Entity + 1 migration cho các bảng trên | Build 0 lỗi; migration lên/xuống được; API cũ vẫn chạy |
| 2 | Script lấy 45 sản phẩm thật bản VI và EN ra JSON (bỏ chữ "RƯỢU"/"SAKE" ở đầu tên) | Kiểm tay 5 sản phẩm khớp với site |
| 3 | Importer nạp JSON vào DB, chạy lại không trùng | 45 sản phẩm; chạy 2 lần số dòng không đổi |
| 4 | Search đa ngôn ngữ: đưa tag, brand, thuộc tính, VI + EN vào index; thử model đa ngôn ngữ; golden set theo hàng thật | Bộ test chạy ra số recall/MRR trên dữ liệu thật |
