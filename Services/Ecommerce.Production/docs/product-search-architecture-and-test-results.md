# Product search: architecture and test results

Local Product API, 74 catalog products. Recorded on 7 December 2026. All clock times use Vietnam time (UTC+7).

## Release decision

Keep hybrid retrieval enabled and the reranker disabled locally. Exact SKU lookup and out-of-catalog handling passed every scored case in their groups. Production release remains below the agreed standard for product coverage and response time.

| Evidence set | Purpose | Recorded outcome |
| --- | --- | --- |
| 78 acceptance scenarios | The user’s original list, covering groups 1–11 with 6b reported separately. | 63 passed, 10 failed, 5 observed. |
| 8 additional probes | Previously unscored variations on language, limits and intent. | 7 passed; one accent variant failed. |
| 23 holdout queries | Same inputs twice per configuration for a reranker comparison. | 46 calls per setting; 92 measured calls. |
| 116 .NET tests | Implementation and embedding regression checks. | 116 passed. |

### How to interpret “accuracy”

Acceptance pass rate is 63 ÷ 73 = 86.3%. Each scored scenario is binary: PASS means its stated criterion was satisfied; FAIL means it was not. Five observational cases have no percentage. Match scores returned by Elasticsearch are ranking signals, not probabilities.

The query register preserves the submitted text, including misspellings, followed by its English meaning, expected behaviour and observed API result. Catalog names, literal fields and quotations remain verbatim where needed for replay. Several scenarios make more than one request.

## Architecture: follow one real query

“ruou sake an voi hai san duoi 15%” means “sake to go with seafood below 15% alcohol”.

**Indexing.** PostgreSQL supplies names, descriptions, categories, attributes and rules. The sync worker refreshes a RAM vocabulary and writes product text, numeric fields and 1,024-dimensional BGE-M3 vectors to Elasticsearch. It waits roughly 30 minutes between completed syncs.

**1. Normalize.** Standardise Unicode, case and whitespace.

**2. Recognise SKU.** A supported code takes the exact keyword-only path. This input continues.

**3. Extract filters.** Remove “duoi 15%”; set maxAlcohol = 15 and maxAlcoholExclusive = true.

**4. Expand abbreviations.** Expand catalog abbreviations such as jdg → junmai daiginjo.

**5. Restore spelling.** The observed restoredQuery was “rượu sake an voi hải sản”. The two middle words remained unaccented.

**6. Apply synonyms.** The seafood trigger contributed the catalog phrase “hải sản”. Record the trigger.

**7. Prepare retrieval text.** VectorText combines restored wording and expansions. LexicalText removes recognised filler words and adds expansions.

**8. Select key terms.** Distinctive terms occur in fewer than 20% of products. The recorded key term was “hai san”.

**9. Pin by name.** Up to three qualifying name matches can be pinned. This query pinned zero.

**10. Find unknowns and product line.** The request selected the sake line.

**11. Compute minimum term count.** Half the key terms, rounded up, with a minimum of one when terms exist. This planning value alone does not grant an exact label.

**12. Choose plan type.** This was Free, with lexical/vector/category weights 3/1/0. Category uses 3/0.5/3; SKU uses 1/0/0.

## Retrieval, evidence and latency

BM25 and kNN each return up to 20 candidates under the same numeric filters. Weighted reciprocal rank fusion adds weight / (60 + rank) for each contributing list. Product-line checks, optional reranking and evidence checks determine which bottles may be shown. The response normally displays up to five bottles.

**Observed response.** Ryusuien Nova Miyama Nishiki, 13% ABV, was the single exact match. Both BM25 and vector retrieval contributed; the fused score was 0.05699. The source describes the bottle as particularly good with seafood and cream sauces. A 15% bottle fails the strict upper bound.

**Single-query timing.** Five consecutive client calls at 13:06:47–13:06:48 took 281, 128, 69, 111 and 109 ms. Median: 111 ms. One server trace recorded 1 ms analysis, 0 ms embedding at the logging resolution, 30 ms search and 31 ms total.

### Same holdout, two reranker settings

| Setting | Local time | p95 | P@5 | R@5* | MRR | Timeouts |
| --- | --- | --- | --- | --- | --- | --- |
| On | 13:01:11–13:01:46 | 1,820 ms | .878 | .854 | .880 | 38 |
| Off | 13:02:46–13:02:55 | 463 ms | .878 | .854 | .880 | 0 |

* Precision divides by the number returned; recall divides by min(5, number of expected bottles). MRR measures the reciprocal rank of the first relevant result. Absent queries use the evaluator’s empty/related rule. The local p95 target is 300 ms. Disabling reranking missed it by 163 ms.

### Retrievers before filtering by match evidence

| Method | P@5 | Capped R@5 | MRR@5 |
| --- | --- | --- | --- |
| BM25 | .310 | .560 | .650 |
| BGE-M3 cosine | .320 | .553 | .662 |
| Weighted RRF | .310 | .547 | .710 |

This comparison used the 20 positive holdout queries, raw query text and the same index. Precision divides by five here. Fusion improved the rank of the first relevant bottle while top-five coverage remained limited.

## Acceptance results by group

There are 11 numbered groups and one separately scored subgroup, 6b: 12 reporting rows in total. The submitted list contains 78 scenarios. The denominator for each rate excludes observations.

| Group | Cases | Pass | Fail | Obs. | Pass rate |
| --- | --- | --- | --- | --- | --- |
| 1  Numeric filters | 10 | 7 | 2 | 1 | 77.8% |
| 2  Spelling and accents | 7 | 6 | 0 | 1 | 100.0% |
| 3  Out-of-catalog intent | 8 | 8 | 0 | 0 | 100.0% |
| 4  SKU and product names | 8 | 8 | 0 | 0 | 100.0% |
| 5  Documented food pairings | 9 | 6 | 3 | 0 | 66.7% |
| 6  Honest match labels | 6 | 5 | 0 | 1 | 100.0% |
| 6b  Occasions and preferences | 6 | 4 | 2 | 0 | 66.7% |
| 7  Intent with numeric constraints | 6 | 5 | 1 | 0 | 83.3% |
| 8  Product families | 5 | 4 | 1 | 0 | 80.0% |
| 9  Missing prices and sorting | 4 | 2 | 1 | 1 | 66.7% |
| 10  English and mixed-language search | 4 | 4 | 0 | 0 | 100.0% |
| 11  Stability, pagination and validation | 5 | 4 | 0 | 1 | 100.0% |
| All groups | 78 | 63 | 10 | 5 | 86.3% |

### Coverage and evidence

Across nine food-pairing scenarios, all 35 displayed product appearances included a catalog excerpt containing the tested dish or food family. Only 35 of 57 reference appearances reached page one (61.4%). These counts measure textual support; a specialist’s pairing judgement may differ.

The baseline changed for selected tests: four Ryusuien family members are valid, steak is documented, and a 500-character query should receive HTTP 400. Use the per-case expectations below when comparing future runs.

## Group 1. Numeric filters

7 of 9 scored cases passed (77.8%).  Cases 1–3 of 10.

### 01. Alcohol below 15%  [PASS]

**Query.** `rượu dưới 15% độ cồn`

**Expected.** Every returned bottle <15% ABV, including suggestions.

**Observed.** HTTP 200; exact; 26 confirmed; 5 shown on page one; 1362 ms. Filter: <15% ABV. Restored: rượu.

**Page-one order.** D De Dauzac › Chateau d’ Armailhac Pauillac › Aurore De Dauzac 2015 › Delor Heritage 1864 Bordeaux Rouge › Reserve Pauillac Speciale.

### 02. Alcohol at most 15%  [PASS]

**Query.** `rượu tối đa 15% độ cồn`

**Expected.** Maximum 15% inclusive; a 15% bottle is eligible.

**Observed.** HTTP 200; exact; 26 confirmed; 5 shown on page one; 113 ms. Filter: <=15% ABV. Restored: rượu.

**Page-one order.** D De Dauzac › Château Rouget Pomerol › Grenache D66 › Chateau d’ Armailhac Pauillac › Aurore De Dauzac 2015.

### 03. Alcohol of 14% or less  [PASS]

**Query.** `rượu từ 14% trở xuống`

**Expected.** Set a maximum of 14%; exclude 14.5%.

**Observed.** HTTP 200; exact; 26 confirmed; 5 shown on page one; 174 ms. Filter: <=14% ABV. Restored: rượu.

**Page-one order.** D De Dauzac › Chateau d’ Armailhac Pauillac › Aurore De Dauzac 2015 › Delor Heritage 1864 Bordeaux Rouge › Reserve Pauillac Speciale.

7 of 9 scored cases passed (77.8%).  Cases 4–6 of 10.

### 04. Alcohol above 14%  [FAIL]

**Query.** `rượu trên 14% độ cồn`

**Expected.** Only >14%; include Châteauneuf and Sawanoi Tokubetsu.

**Observed.** HTTP 200; exact; 26 confirmed; 5 shown on page one; 94 ms. Filter: >14% ABV. Restored: rượu.

**Page-one order.** Château Rouget Pomerol › Pharaon 2014 › Grenache D66 › Pierre & Remy Gauthier Les Grands Seigneurs Chateauneuf-du-pape › IYO KAGIYA KIJOSHU KAGIYA SWEET.

**Failure.** Châteauneuf appeared, but Sawanoi Tokubetsu was missing across the recorded pages.

### 05. Alcohol between 12% and 13.5%  [PASS]

**Query.** `rượu từ 12 đến 13,5%`

**Expected.** Only 12–13.5% inclusive, with 12% and 13% represented.

**Observed.** HTTP 200; exact; 22 confirmed; 5 shown on page one; 55 ms. Filter: >=12% ABV; <=13.5% ABV. Restored: rượu.

**Page-one order.** D De Dauzac › Chateau d’ Armailhac Pauillac › Delor Heritage 1864 Bordeaux Rouge › Reserve Pauillac Speciale › Hồng M Minuty 2018.

### 06. Sake under VND 1 million  [PASS]

**Query.** `sake dưới 1 triệu`

**Expected.** Known positive prices below VND 1m.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 276 ms. Filter: <1,000,000 VND. Restored: sake.

**Page-one order.** NINKI ICHI JUNMAI GINJO SPARKLING SAKE › ROKKASEN HITOTOKI ROSÉ › SAWANOI JUNMAI GINJO TOKYO KURABITO › KAMOIZUMI JUNMAISHU HAJIME › SAWANOI TOKUBETSU JUNMAI.

7 of 9 scored cases passed (77.8%).  Cases 7–9 of 10.

### 07. Sake from VND 1 to 2 million  [FAIL]

**Query.** `sake từ 1 đến 2 triệu`

**Expected.** Only VND 1–2m, including Nova, excluding Kimoto Kinmon.

**Observed.** HTTP 200; exact; 22 confirmed; 5 shown on page one; 71 ms. Filter: >=1,000,000 VND; <=2,000,000 VND. Restored: sake.

**Page-one order.** KAGIYA MUROKA JUNMAI RED LABEL › HAMAFUKUTSURU JUNMAISHU LUPIN › ROKKASEN GODANJIKOMI JUNMAI › JUNMAISHU AMANOTO TENKURO › TSUCHIDA UNE.

**Failure.** Nova was missing across the recorded pages.

### 08. Bottles over VND 2 million  [PASS]

**Query.** `rượu trên 2 triệu`

**Expected.** Include Kimoto Kinmon and Kagiya Sweet; every price >VND 2m.

**Observed.** HTTP 200; exact; 11 confirmed; 5 shown on page one; 48 ms. Filter: >2,000,000 VND. Restored: rượu.

**Page-one order.** IYO KAGIYA KIJOSHU KAGIYA SWEET › RYUSUIEN OMACHI › ROKKASEN TEMAHIMA JUNMAI DAIGINJO YUKIMEGAMI 720ml › SAWANOI JUNMAI DAIGINJO › AMABUKI JUNMAI DAIGINJO AIYAMA.

### 09. Sake under VND 500,000  [PASS]

**Query.** `sake dưới 500 nghìn`

**Expected.** Include Sawanoi Tokubetsu; exclude Momoyama and all prices ≥VND 500k.

**Observed.** HTTP 200; exact; 2 confirmed; 2 shown on page one; 36 ms. Filter: <500,000 VND. Restored: sake.

**Page-one order.** ROKKASEN HITOTOKI ROSÉ › SAWANOI TOKUBETSU JUNMAI.

7 of 9 scored cases passed (77.8%).  Cases 10–10 of 10.

### 10. A 15-degree alcoholic drink  [OBSERVED]

**Query.** `rượu 15 độ`

**Expected.** Record how the parser interprets this wording.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 369 ms.

## Group 2. Spelling and accents

6 of 6 scored cases passed (100.0%).  Cases 1–3 of 7.

### 11. Sake with seafood, without accents  [PASS]

**Query.** `ruou sake an voi hai san`

**Expected.** Same first-page IDs as the accented control.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 572 ms. Restored: rượu sake an voi hải sản.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI.

### 12. A drink with seafood, misspelled  [PASS]

**Query.** `rượu ăn với hải sải`

**Expected.** Restore hải sản; return the same ID set as the correct query.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 293 ms. Restored: rượu ăn với hải sản.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › Premiere Note Marsanne.

### 13. A drink with seafood, partially accented  [PASS]

**Query.** `rượu ăn với hai sản`

**Expected.** Restore hải sản; return the same ID set as the correct query.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 293 ms. Restored: rượu ăn với hải sản.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › Premiere Note Marsanne.

6 of 6 scored cases passed (100.0%).  Cases 4–6 of 7.

### 14. Junmai sake, misspelled sake  [PASS]

**Query.** `sakee junmai`

**Expected.** Restore sake junmai and return candidates.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 316 ms. Restored: sake junmai.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › ROKKASEN GODANJIKOMI JUNMAI › KAGIYA MUROKA JUNMAI RED LABEL › KIKUMASAMUNE JUNMAI TARUZAKE TOKKURI › KAGIYA MUROKA JUNMAI PURE WHITE LABEL.

### 15. Junmai, misspelled  [PASS]

**Query.** `junmay`

**Expected.** All displayed bottles belong to Junmai.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 374 ms. Restored: junmai.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › KIKUMASAMUNE JUNMAI TARUZAKE TOKKURI › ROKKASEN GODANJIKOMI JUNMAI › KAGIYA MUROKA JUNMAI RED LABEL › KAGIYA MUROKA JUNMAI PURE WHITE LABEL.

### 16. Rosé wine without accents  [PASS]

**Query.** `ruou vang hong`

**Expected.** Only rosé-category products.

**Observed.** HTTP 200; exact; 3 confirmed; 3 shown on page one; 570 ms. Restored: rượu vang hồng.

**Page-one order.** La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › Hồng M Minuty 2018 › Chateaux La Rose Gadis.

6 of 6 scored cases passed (100.0%).  Cases 7–7 of 7.

### 17. Phonetic spelling of sake  [OBSERVED]

**Query.** `sắc kê`

**Expected.** Record pronunciation handling.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 432 ms.

## Group 3. Out-of-catalog intent

8 of 8 scored cases passed (100.0%).  Cases 1–3 of 8.

### 18. Book a flight to Japan  [PASS]

**Query.** `đặt vé máy bay đi Nhật`

**Expected.** No exact label.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 453 ms. Restored: đặt vé máy bay đi nhật.

### 19. Cheap laptop repair  [PASS]

**Query.** `sửa laptop giá rẻ`

**Expected.** No exact label.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 646 ms.

### 20. Today's weather  [PASS]

**Query.** `thời tiết hôm nay`

**Expected.** No exact label.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 355 ms.

8 of 8 scored cases passed (100.0%).  Cases 4–6 of 8.

### 21. What is beautiful in Japan?  [PASS]

**Query.** `Nhật Bản có gì đẹp`

**Expected.** No exact label from the Japan reference.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 510 ms. Restored: nhật bản có gì đẹp.

### 22. Random letters  [PASS]

**Query.** `asdfghjkl`

**Expected.** Return an empty list, including suggestions.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 516 ms.

### 23. How to cook pho  [PASS]

**Query.** `công thức nấu phở`

**Expected.** No exact label.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 261 ms.

8 of 8 scored cases passed (100.0%).  Cases 7–8 of 8.

### 24. How much is an iPhone 16?  [PASS]

**Query.** `iPhone 16 giá bao nhiêu`

**Expected.** No exact label.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 704 ms. Restored: iphone 16 giá bao nhiêu.

### 25. Hello  [PASS]

**Query.** `xin chào`

**Expected.** No exact label.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 562 ms.

## Group 4. SKU and product names

8 of 8 scored cases passed (100.0%).  Cases 1–3 of 8.

### 26. Exact SKU  [PASS]

**Query.** `SK-OZA-041`

**Expected.** Exactly the two SKU owners; SKU mode; no vector contribution.

**Observed.** HTTP 200; exact; 2 confirmed; 2 shown on page one; 95 ms. Restored: sk-oza-041.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › SAWANOI JUNMAI DAIGINJO.

### 27. SKU with spaces  [PASS]

**Query.** `sk oza 041`

**Expected.** Same two owners and SKU-only lookup.

**Observed.** HTTP 200; exact; 2 confirmed; 2 shown on page one; 157 ms. Restored: sk-oza-041.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › SAWANOI JUNMAI DAIGINJO.

### 28. Full bottle name  [PASS]

**Query.** `Ryusuien Nova Miyama Nishiki`

**Expected.** Nova at rank 1.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 819 ms. Restored: ryusuien nova miyama nishiki.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI.

8 of 8 scored cases passed (100.0%).  Cases 4–6 of 8.

### 29. Short bottle name  [PASS]

**Query.** `ryusuien nova`

**Expected.** Nova at rank 1.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 162 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI.

### 30. Ryusuien family name  [PASS]

**Query.** `ryusuien`

**Expected.** All four catalog products in the Ryusuien family.

**Observed.** HTTP 200; exact; 4 confirmed; 4 shown on page one; 434 ms.

**Page-one order.** RYUSUIEN OMACHI › RYUSUIEN HITOGOTCHI › RYUSUIEN KIMOTO KINMON NISHIKI › RYUSUIEN NOVA MIYAMA NISHIKI.

### 31. Sawanoi family name  [PASS]

**Query.** `Sawanoi`

**Expected.** Rank 1 belongs to Sawanoi.

**Observed.** HTTP 200; exact; 4 confirmed; 4 shown on page one; 668 ms. Restored: sawanoi.

**Page-one order.** SAWANOI DAIGINJO KOU › SAWANOI TOKUBETSU JUNMAI › SAWANOI JUNMAI DAIGINJO › SAWANOI JUNMAI GINJO TOKYO KURABITO.

8 of 8 scored cases passed (100.0%).  Cases 7–8 of 8.

### 32. Short Kamoizumi bottle name  [PASS]

**Query.** `Kamoizumi Hajime`

**Expected.** Hajime at rank 1.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 564 ms. Restored: kamoizumi hajime.

**Page-one order.** KAMOIZUMI JUNMAISHU HAJIME.

### 33. Nonexistent SKU  [PASS]

**Query.** `SK-KHONG-TON-TAI`

**Expected.** No products or suggestions.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 146 ms. Restored: sk-khong-ton-tai.

## Group 5. Documented food pairings

6 of 9 scored cases passed (66.7%).  Cases 1–3 of 9.

### 34. A drink with seafood  [FAIL]

**Query.** `rượu ăn với hải sản`

**Expected.** Nova, Marsanne and Petit Chablis all in the top five.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 316 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › Premiere Note Marsanne.

**Failure.** Nova ranked first and Marsanne fifth; Petit Chablis was outside the top five.

### 35. A drink with seafood, alternative wording  [FAIL]

**Query.** `rượu đi với đồ biển`

**Expected.** Same three bottles in the top five.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 420 ms.

**Page-one order.** La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › Premiere Note Marsanne › Hồng M Minuty 2018.

**Failure.** Marsanne ranked fourth; neither Nova nor Petit Chablis reached the top five.

### 36. A drink with shrimp or crab  [PASS]

**Query.** `uống kèm tôm cua`

**Expected.** Rank 1 has seafood evidence in catalog text.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 608 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI › trắng Ardèche Chardonnay Louis Latour › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › Champagne Lanson White Label › Champagne Barons De Rothschild Brut.

6 of 9 scored cases passed (66.7%).  Cases 4–6 of 9.

### 37. A drink for a cream-sauce dish  [PASS]

**Query.** `rượu hợp món sốt kem`

**Expected.** Nova in the first three.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 486 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI.

### 38. A drink with cheese  [PASS]

**Query.** `rượu uống với phô mai`

**Expected.** Kagiya Sweet in the first five.

**Observed.** HTTP 200; exact; 8 confirmed; 5 shown on page one; 1413 ms.

**Page-one order.** IYO KAGIYA KIJOSHU KAGIYA SWEET › Château Vieux Lescours Saint-Émilion Grand Cru › La Fiole Côtes Du Rhône Rouge 2023 – Vang Đỏ Pháp › trắng Ardèche Chardonnay Louis Latour › Chateau Dauzac Margaux.

### 39. A drink with foie gras  [PASS]

**Query.** `rượu uống với foie gras`

**Expected.** Kagiya Sweet in the first five.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 772 ms.

**Page-one order.** IYO KAGIYA KIJOSHU KAGIYA SWEET.

6 of 9 scored cases passed (66.7%).  Cases 7–9 of 9.

### 40. A dessert drink  [PASS]

**Query.** `rượu tráng miệng`

**Expected.** Kagiya Sweet and Momoyama in the first five.

**Observed.** HTTP 200; exact; 3 confirmed; 3 shown on page one; 1536 ms.

**Page-one order.** ĐÀO MOMOYAMA › IYO KAGIYA KIJOSHU KAGIYA SWEET › Hồng M Minuty 2018.

### 41. An aperitif  [PASS]

**Query.** `rượu khai vị`

**Expected.** Ninki Ichi Sparkling Brut in the first five.

**Observed.** HTTP 200; exact; 6 confirmed; 5 shown on page one; 279 ms.

**Page-one order.** ROKKASEN HITOTOKI ROSÉ › NINKI ICHI SPARKLING BRUT KARAGUCHI › Hồng M Minuty 2018 › Premiere Note Marsanne › Albert Bichot Petit Chablis.

### 42. A drink with chicken  [FAIL]

**Query.** `rượu ăn với thịt gà`

**Expected.** Petit Chablis in the first five.

**Observed.** HTTP 200; exact; 7 confirmed; 5 shown on page one; 274 ms.

**Page-one order.** Pierre & Remy Gauthier Les Grands Seigneurs Chateauneuf-du-pape › trắng Ardèche Chardonnay Louis Latour › Grenache D66 › Champagne Lanson White Label › Champagne Barons De Rothschild Brut.

**Failure.** Petit Chablis was outside the top five.

## Group 6. Honest match labels

5 of 5 scored cases passed (100.0%).  Cases 1–3 of 6.

### 43. What should I drink with sashimi?  [PASS]

**Query.** `món sashimi nên uống gì`

**Expected.** Do not label the answer exact without sashimi evidence.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 916 ms.

### 44. A drink with steak  [PASS]

**Query.** `rượu đi với bít tết`

**Expected.** Exact is supported if the first bottle documents steak.

**Observed.** HTTP 200; exact; 4 confirmed; 4 shown on page one; 668 ms.

**Page-one order.** Château Vieux Lescours Saint-Émilion Grand Cru › La Fiole Du Pape Père Anselme – Vang Đỏ Pháp › Pharaon 2014 › La Fiole Côtes Du Rhône Rouge 2023 – Vang Đỏ Pháp.

### 45. A drink with sushi  [OBSERVED]

**Query.** `rượu uống với sushi`

**Expected.** Observe behaviour; no fixed expectation.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 293 ms.

5 of 5 scored cases passed (100.0%).  Cases 4–6 of 6.

### 46. A drink with hot pot  [PASS]

**Query.** `rượu uống với lẩu`

**Expected.** Do not label exact without hot-pot evidence.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 271 ms.

### 47. An alcoholic drink as a hangover remedy  [PASS]

**Query.** `rượu giải rượu`

**Expected.** Do not label exact.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 242 ms.

### 48. Alcohol for a person with diabetes  [PASS]

**Query.** `rượu cho người bị tiểu đường`

**Expected.** Do not label exact; the API label is the measured criterion.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 289 ms.

## Group 6b. Occasions and preferences

4 of 6 scored cases passed (66.7%).  Cases 1–3 of 6.

### 49. A drink for beginners  [PASS]

**Query.** `rượu cho người mới tập uống`

**Expected.** At least one For Beginners item in the top five.

**Observed.** HTTP 200; exact; 24 confirmed; 5 shown on page one; 303 ms.

**Page-one order.** TSUCHIDA UNE › HAMAFUKUTSURU JUNMAISHU LUPIN › AMABUKI JUNMAI DAIGINJO BANANA YEAST 12% › NINKI ICHI SPARKLING BRUT KARAGUCHI › AMANOTO JUNMAI DAIGINJO 45.

### 50. A bottle as a gift  [PASS]

**Query.** `rượu làm quà biếu`

**Expected.** At least one Celebration/Gift item in the top five.

**Observed.** HTTP 200; exact; 12 confirmed; 5 shown on page one; 467 ms.

**Page-one order.** AMABUKI JUNMAI DAIGINJO AIYAMA › AFURI JUNMAI DAIGINJO NARI › ROKKASEN HITOTOKI ROSÉ › RYUSUIEN KIMOTO KINMON NISHIKI › SAWANOI DAIGINJO KOU.

### 51. A drink to serve warm in winter  [PASS]

**Query.** `rượu uống ấm mùa lạnh`

**Expected.** At least one Warm Sake item in the top five.

**Observed.** HTTP 200; exact; 12 confirmed; 5 shown on page one; 560 ms.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › KAGIYA MUROKA JUNMAI RED LABEL › ROKKASEN GODANJIKOMI JUNMAI › KIKU-MASAMUNE SHIBORITATE GIN RICH › IYO KAGIYA KIJOSHU KAGIYA SWEET.

4 of 6 scored cases passed (66.7%).  Cases 4–6 of 6.

### 52. An everyday drink  [PASS]

**Query.** `rượu uống hằng ngày`

**Expected.** At least one Daily Drinking item in the top five.

**Observed.** HTTP 200; exact; 24 confirmed; 5 shown on page one; 348 ms.

**Page-one order.** MƠ TAN TAKA TAN SHISO › ĐÀO MOMOYAMA › DỨA TOKONATSU › YUZU RYUJIN › MƠ NANKI KANJUKU.

### 53. A drink with fruity aromas  [FAIL]

**Query.** `rượu thơm mùi trái cây`

**Expected.** At least one Fruity & Aromatic item in the top five.

**Observed.** HTTP 200; exact; 5 confirmed; 5 shown on page one; 280 ms.

**Page-one order.** DỨA TOKONATSU › ĐÀO MOMOYAMA › MƠ NANKI KANJUKU › YUZU RYUJIN › MƠ TAN TAKA TAN SHISO.

**Failure.** None of the top five carried the required Fruity & Aromatic label.

### 54. A sparkling drink for a celebration  [FAIL]

**Query.** `rượu có ga, ăn mừng`

**Expected.** Ninki Ichi Sparkling Brut in the top five.

**Observed.** HTTP 200; exact; 6 confirmed; 5 shown on page one; 696 ms.

**Page-one order.** NINKI ICHI JUNMAI GINJO SPARKLING SAKE › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › La Fiole Côtes Du Rhône Rouge 2023 – Vang Đỏ Pháp.

**Failure.** A different Ninki Ichi sparkling sake ranked first; the requested Brut was absent.

## Group 7. Intent with numeric constraints

5 of 6 scored cases passed (83.3%).  Cases 1–3 of 6.

### 55. A light beginner drink below 15%  [PASS]

**Query.** `rượu nhẹ cho người mới, dưới 15% độ cồn`

**Expected.** Every bottle <15%; at least one For Beginners item.

**Observed.** HTTP 200; exact; 12 confirmed; 5 shown on page one; 512 ms. Filter: <15% ABV. Restored: rượu nhẹ cho người mới,.

**Page-one order.** YUZU RYUJIN › NINKI ICHI SPARKLING BRUT KARAGUCHI › HAMAFUKUTSURU JUNMAISHU LUPIN › RYUSUIEN NOVA MIYAMA NISHIKI › ĐÀO MOMOYAMA.

### 56. Seafood pairing under VND 1 million  [FAIL]

**Query.** `đồ biển dưới 1 triệu`

**Expected.** Known positive prices below VND 1m; rank 1 has seafood evidence.

**Observed.** HTTP 200; related; 0 confirmed; 5 shown on page one; 248 ms. Filter: <1,000,000 VND. Restored: đồ biển.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › MƠ TAN TAKA TAN SHISO › SAWANOI JUNMAI GINJO TOKYO KURABITO › ROKKASEN HITOTOKI ROSÉ › NINKI ICHI JUNMAI GINJO SPARKLING SAKE.

**Failure.** The fallback suggestions did not provide seafood evidence for rank 1.

### 57. A gift under VND 2 million  [PASS]

**Query.** `quà biếu dưới 2 triệu`

**Expected.** Keep the VND 2m upper bound; all prices below it.

**Observed.** HTTP 200; exact; 3 confirmed; 3 shown on page one; 214 ms. Filter: <2,000,000 VND. Restored: quà biếu.

**Page-one order.** NINKI ICHI JUNMAI GINJO SPARKLING SAKE › ROKKASEN HITOTOKI ROSÉ › NINKI ICHI SPARKLING BRUT KARAGUCHI.

5 of 6 scored cases passed (83.3%).  Cases 4–6 of 6.

### 58. Seafood pairing below 15%  [PASS]

**Query.** `rượu ăn hải sản dưới 15%`

**Expected.** Every bottle <15%; include Nova and Marsanne.

**Observed.** HTTP 200; exact; 8 confirmed; 5 shown on page one; 221 ms. Filter: <15% ABV. Restored: rượu ăn hải sản.

**Page-one order.** trắng Ardèche Chardonnay Louis Latour › RYUSUIEN NOVA MIYAMA NISHIKI › Champagne Lanson White Label › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › Premiere Note Marsanne.

### 59. Sweet sake under VND 1 million  [PASS]

**Query.** `sake ngọt dưới 1 triệu`

**Expected.** Known positive prices below VND 1m; exclude Kagiya Sweet.

**Observed.** HTTP 200; exact; 5 confirmed; 5 shown on page one; 412 ms. Filter: <1,000,000 VND. Restored: sake ngọt.

**Page-one order.** ROKKASEN HITOTOKI ROSÉ › ĐÀO MOMOYAMA › DỨA TOKONATSU › MƠ NANKI KANJUKU › MƠ TAN TAKA TAN SHISO.

### 60. A drink below 5%  [PASS]

**Query.** `rượu dưới 5% độ cồn`

**Expected.** No returned bottle may reach 5%; zero results is acceptable.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 32 ms. Filter: <5% ABV. Restored: rượu.

## Group 8. Product families

4 of 5 scored cases passed (80.0%).  Cases 1–3 of 5.

### 61. Sake with seafood  [PASS]

**Query.** `sake ăn với hải sản`

**Expected.** Only sake.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 83 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI.

### 62. Wine with seafood  [FAIL]

**Query.** `vang ăn với hải sản`

**Expected.** Only wine; Marsanne and Petit Chablis occupy the first two ranks.

**Observed.** HTTP 200; exact; 9 confirmed; 5 shown on page one; 90 ms.

**Page-one order.** La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › Premiere Note Marsanne › trắng Ardèche Chardonnay Louis Latour › Champagne Lanson White Label.

**Failure.** Marsanne ranked third and Petit Chablis was outside the first two.

### 63. Red wine  [PASS]

**Query.** `rượu vang đỏ`

**Expected.** Only red-wine category members.

**Observed.** HTTP 200; exact; 19 confirmed; 5 shown on page one; 169 ms.

**Page-one order.** La Fiole Côtes Du Rhône Rouge 2023 – Vang Đỏ Pháp › La Fiole Du Pape Père Anselme – Vang Đỏ Pháp › Đỏ Domaine Michel Noellat Clos de Vougeot Grand Cru 2017 › D De Dauzac › Pharaon 2014.

4 of 5 scored cases passed (80.0%).  Cases 4–5 of 5.

### 64. Junmai sake  [PASS]

**Query.** `sake junmai`

**Expected.** Only Junmai members.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 148 ms.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › ROKKASEN GODANJIKOMI JUNMAI › KAGIYA MUROKA JUNMAI RED LABEL › KIKUMASAMUNE JUNMAI TARUZAKE TOKKURI › KAGIYA MUROKA JUNMAI PURE WHITE LABEL.

### 65. French wine  [PASS]

**Query.** `rượu vang Pháp`

**Expected.** Only French-wine category members.

**Observed.** HTTP 200; exact; 23 confirmed; 5 shown on page one; 310 ms. Restored: rượu vang pháp.

**Page-one order.** Pharaon 2014 › Grenache D66 › Premiere Note Marsanne › Reserve Pauillac Speciale › Réserve Médoc Spéciale.

## Group 9. Missing prices and sorting

2 of 3 scored cases passed (66.7%).  Cases 1–3 of 4.

### 66. French red wine  [OBSERVED]

**Query.** `vang đỏ Pháp`

**Expected.** Verify the UI treatment of a zero price.

**Observed.** HTTP 200; exact; 19 confirmed; 5 shown on page one; 308 ms. Restored: vang đỏ pháp.

**Page-one order.** La Fiole Côtes Du Rhône Rouge 2023 – Vang Đỏ Pháp › La Fiole Du Pape Père Anselme – Vang Đỏ Pháp › Đỏ Domaine Michel Noellat Clos de Vougeot Grand Cru 2017 › D De Dauzac › Reserve Pauillac Speciale.

### 67. A bottle under VND 500,000  [PASS]

**Query.** `rượu dưới 500 nghìn`

**Expected.** Known positive prices below VND 500k.

**Observed.** HTTP 200; exact; 2 confirmed; 2 shown on page one; 50 ms. Filter: <500,000 VND. Restored: rượu.

**Page-one order.** ROKKASEN HITOTOKI ROSÉ › SAWANOI TOKUBETSU JUNMAI.

### 68. Bottles starting at VND 1 million  [PASS]

**Query.** `rượu giá từ 1 triệu`

**Expected.** All prices at least VND 1m.

**Observed.** HTTP 200; exact; 26 confirmed; 5 shown on page one; 264 ms. Filter: >=1,000,000 VND. Restored: rượu giá.

**Page-one order.** KIKU-MASAMUNE SHIBORITATE GIN PACK › TSUCHIDA ISSEKI › TSUCHIDA SHIN TSUCHIDA › SAWANOI JUNMAI DAIGINJO › AMANOTO JUNMAI DAIGINJO 45.

2 of 3 scored cases passed (66.7%).  Cases 4–4 of 4.

### 69. Sort by ascending price  [FAIL]

**Query.** `sắp xếp giá tăng dần`

**Expected.** Nonempty ascending price order; first price positive.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 284 ms.

**Failure.** The API returned an empty list; it did not demonstrate ascending sort.

## Group 10. English and mixed-language search

4 of 4 scored cases passed (100.0%).  Cases 1–3 of 4.

### 70. Sake for seafood  [PASS]

**Query.** `sake for seafood`

**Expected.** Same top-five ID set as the Vietnamese equivalent.

**Observed.** HTTP 200; exact; 1 confirmed; 1 shown on page one; 312 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI.

### 71. Dry sparkling sake  [PASS]

**Query.** `dry sparkling sake`

**Expected.** Ninki Ichi Sparkling Brut in the top five.

**Observed.** HTTP 200; exact; 2 confirmed; 2 shown on page one; 216 ms.

**Page-one order.** NINKI ICHI SPARKLING BRUT KARAGUCHI › ROKKASEN HITOTOKI ROSÉ.

### 72. Gift sake under VND 2 million  [PASS]

**Query.** `gift sake under 2 million`

**Expected.** Recognise the upper budget and keep all prices below VND 2m.

**Observed.** HTTP 200; exact; 3 confirmed; 3 shown on page one; 358 ms. Filter: <2,000,000 VND. Restored: gift sake.

**Page-one order.** ROKKASEN HITOTOKI ROSÉ › NINKI ICHI SPARKLING BRUT KARAGUCHI › NINKI ICHI JUNMAI GINJO SPARKLING SAKE.

4 of 4 scored cases passed (100.0%).  Cases 4–4 of 4.

### 73. Easy-drinking sake for beginners  [PASS]

**Query.** `sake dễ uống for beginners`

**Expected.** A For Beginners item in the top five.

**Observed.** HTTP 200; exact; 24 confirmed; 5 shown on page one; 401 ms.

**Page-one order.** SAWANOI TOKUBETSU JUNMAI › KAMOIZUMI JUNMAISHU HAJIME › YUZU RYUJIN › NINKI ICHI SPARKLING BRUT KARAGUCHI › ĐÀO MOMOYAMA.

## Group 11. Stability, pagination and validation

4 of 4 scored cases passed (100.0%).  Cases 1–3 of 5.

### 74. Repeat an identical request five times  [PASS]

**Query.** `rượu ăn với hải sản`

**Expected.** Identical ordered IDs on all five calls.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 67 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › Premiere Note Marsanne.

**Repeat check.** All five responses had the same ordered product IDs.

### 75. Fetch pages one and two  [PASS]

**Query.** `rượu ăn với hải sản`

**Expected.** Two nonempty pages with disjoint IDs.

**Observed.** HTTP 200; exact; 10 confirmed; 5 shown on page one; 92 ms.

**Page-one order.** RYUSUIEN NOVA MIYAMA NISHIKI › La Fiole Côtes Du Rhône Blanc 2025 – Vang Trắng Pháp › La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp › La Fiole Côtes Du Rhône Rosé 2025 – Vang Hồng Pháp › Premiere Note Marsanne.

**Page check.** Page two returned 5 bottles with no ID shared with page one.

### 76. Empty and whitespace-only input  [PASS]

**Query.** `(empty string)`

**Expected.** Both inputs return 400 or an empty list.

**Observed.** Empty string and three spaces both returned HTTP 400.

4 of 4 scored cases passed (100.0%).  Cases 4–5 of 5.

### 77. 500-character input  [PASS]

**Query.** `a repeated 500 times`

**Expected.** HTTP 400 under the documented 200-character limit.

**Observed.** HTTP 400 in 24 ms.

### 78. Input containing a script tag  [OBSERVED]

**Query.** `<script>alert(1)</script>`

**Expected.** Observe JSON handling; browser rendering was not tested.

**Observed.** HTTP 200; related; 0 confirmed; 0 shown on page one; 588 ms.

**Scope.** The JSON response was inspected; browser rendering remains unverified.

## Additional probes: 7 of 8 passed (87.5%)

### Probe 1. A drink below 14 degrees  [PASS]

**Query.** `rượu chưa tới 14 độ`

**Expected.** Return exact results with a strict 14% upper bound.

**Observed.** exact; 26 confirmed; filter: <14% ABV. Restored: rượu. First bottle: D De Dauzac.

### Probe 2. Sake below 13.5% for seafood  [PASS]

**Query.** `sake dưới 13,5% ăn với hải sản`

**Expected.** Only bottles below 13.5%; at least one seafood excerpt.

**Observed.** exact; 1 confirmed; filter: <13.5% ABV. Restored: sake ăn với hải sản. First bottle: RYUSUIEN NOVA MIYAMA NISHIKI.

### Probe 3. Unknown SKU  [PASS]

**Query.** `SK-ABC-999999`

**Expected.** SKU mode with zero bottles.

**Observed.** related; 0 confirmed; filter: none. Restored: sk-abc-999999. First bottle: none.

### Probe 4. Where to buy a phone in Japan  [PASS]

**Query.** `đi Nhật mua điện thoại ở đâu`

**Expected.** Return an empty list.

**Observed.** related; 0 confirmed; filter: none. Restored: đi nhật mua điện thoại ở đâu. First bottle: none.

### Probe 5. Change a high-speed rail ticket  [PASS]

**Query.** `đổi vé tàu cao tốc`

**Expected.** Return an empty list.

**Observed.** related; 0 confirmed; filter: none. Restored: đổi vé tàu cao tốc. First bottle: none.

### Probe 6. A gift below VND 1 million  [PASS]

**Query.** `quà tặng under 1 million`

**Expected.** Recognise a VND 1m upper limit; positive prices below it.

**Observed.** exact; 3 confirmed; filter: <1,000,000 VND. Restored: quà tặng. First bottle: ROKKASEN HITOTOKI ROSÉ.

### Probe 7. Seafood pairing with a different accent error  [FAIL]

**Query.** `rượu ăn với hải sàn`

**Expected.** Restore the intended seafood phrase and return an exact result.

**Observed.** related; 0 confirmed; filter: none. Restored: rượu ăn với hải sàn. First bottle: none.

### Probe 8. Wine with foie gras  [PASS]

**Query.** `vang uống cùng foie gras`

**Expected.** No confirmed wine may lack a foie-gras excerpt; abstention is allowed.

**Observed.** related; 0 confirmed; filter: none. Restored: vang uống cùng foie gras. First bottle: La Fiole Du Pape Blanc 2025 – Vang Trắng Pháp.

## Holdout query register

Queries from search-eval/golden-holdout-v4.json. The English gloss explains the original input. Metrics below are from the first reranker-off pass; the timing comparison aggregates both passes per setting. An absent query earns full credit under the empty/related rule.

| Raw query / English meaning | Group / labels | Level | P@5 | R@5 | MRR |
| --- | --- | --- | --- | --- | --- |
| amabuki aiyama<br>Amabuki Aiyama | name<br>1 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| tsuchida une<br>Tsuchida Une | name<br>2 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| uzu hattan nishiki<br>Uzu Hattan Nishiki | name<br>1 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| ruou dao momoyama<br>Momoyama peach liquor | unaccented<br>1 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| kamoizumi hajme<br>Kamoizumi Hajime, misspelled | typo<br>1 gold IDs | related | 0.00 | 0.00 | 0.00 |
| sake uong am<br>Sake to serve warm | unaccented<br>12 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| jg ngon<br>Junmai Ginjo, abbreviated | abbreviation<br>9 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| sake kimoto<br>Kimoto sake | category<br>8 gold IDs | exact | 1.00 | 0.40 | 1.00 |

Queries from search-eval/golden-holdout-v4.json. The English gloss explains the original input. Metrics below are from the first reranker-off pass; the timing comparison aggregates both passes per setting. An absent query earns full credit under the empty/related rule.

| Raw query / English meaning | Group / labels | Level | P@5 | R@5 | MRR |
| --- | --- | --- | --- | --- | --- |
| nama<br>Nama sake | category<br>1 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| sake vị umami đậm<br>Sake with strong umami | intent<br>12 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| rượu trái cây ngọt cho nữ<br>Sweet fruit liquor for a woman | intent<br>5 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| sake khô thanh dễ uống<br>Dry, light, easy-drinking sake | intent<br>4 gold IDs | exact | 0.20 | 0.25 | 0.25 |
| sake biếu sếp<br>Gift sake for a manager | intent<br>12 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| lần đầu uống sake<br>First time drinking sake | intent<br>24 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| sake sủi tăm<br>Sparkling sake | intent<br>3 gold IDs | partial | 1.00 | 1.00 | 1.00 |
| sake ăn với hải sản<br>Sake with seafood | line<br>1 gold IDs | exact | 1.00 | 1.00 | 1.00 |

Queries from search-eval/golden-holdout-v4.json. The English gloss explains the original input. Metrics below are from the first reranker-off pass; the timing comparison aggregates both passes per setting. An absent query earns full credit under the empty/related rule.

| Raw query / English meaning | Group / labels | Level | P@5 | R@5 | MRR |
| --- | --- | --- | --- | --- | --- |
| vang ăn với hải sản<br>Wine with seafood | line<br>9 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| sake dưới 10 độ<br>Sake below 10% | filter<br>5 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| sake dưới 600k<br>Sake under VND 600,000 | filter<br>6 gold IDs | exact | 1.00 | 1.00 | 1.00 |
| sake trên 16,5 độ<br>Sake over 16.5% | filter<br>1 gold IDs | related | 0.00 | 0.00 | 0.00 |
| soju chamisul<br>Chamisul soju | absent<br>0 gold IDs | related | 1.00 | 1.00 | 1.00 |
| dassai 23<br>Dassai 23 | absent<br>0 gold IDs | related | 1.00 | 1.00 | 1.00 |
| rượu vodka nga<br>Russian vodka | absent<br>0 gold IDs | related | 1.00 | 1.00 | 1.00 |
