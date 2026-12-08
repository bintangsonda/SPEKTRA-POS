USE [SPK_SPOS_RESTO]
GO
/****** Object:  StoredProcedure [dbo].[RecalcStockBeginBalance] ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

/* ============================================================
   RecalcStockBeginBalance
   ------------------------------------------------------------
   Hitung ulang BeginBalance ke depan mulai @TransDate,
   untuk SEMUA produk & branch (kecuali di-filter).

   Cara kerja:
   - Ambil EndBalance baris terakhir SEBELUM @TransDate sebagai
     seed:  Seed = BeginBalance + QtyIn - QtyOut
   - Begin(tgl pertama >= @TransDate) = Seed
   - Begin(hari berikutnya) = End(hari sebelumnya)
                          = Begin + QtyIn - QtyOut  (berantai)
   - Sampe baris (tanggal) terakhir yang ada di StockProduct.
   - Kalau tidak ada baris >= @TransDate, tidak ada yang diupdate.

   Pemakaian:
     EXEC RecalcStockBeginBalance '2026-11-01'
     EXEC RecalcStockBeginBalance '2026-11-01', 'P00001'      -- 1 produk
     EXEC RecalcStockBeginBalance '2026-11-01', NULL, 'P1'    -- 1 branch
   ============================================================ */
CREATE OR ALTER PROCEDURE [dbo].[RecalcStockBeginBalance]
	@TransDate DATETIME,
	@ProdCode varchar(6) = NULL,
	@Branch   varchar(5) = NULL
AS
BEGIN
	SET NOCOUNT ON;

	-- Normalisasi ke awal hari (buang komponen jam)
	DECLARE @DateFrom DATETIME = CAST(@TransDate AS date);

	-- Cek dulu: ada baris yang perlu dihitung?
	IF NOT EXISTS (
		SELECT 1
		FROM StockProduct
		WHERE [date] >= @DateFrom
		  AND (@ProdCode IS NULL OR ProdCode = @ProdCode)
		  AND (@Branch IS NULL OR Branch = @Branch)
	)
	BEGIN
		RETURN;   -- tidak ada data ke depan, tidak update apa-apa
	END

	;WITH hist AS (
		-- Semua baris mulai tanggal yang disentuh ke depan
		SELECT sp.ProdCode, sp.Branch, sp.[date],
			   sp.QtyIn, sp.QtyOut
		FROM StockProduct sp
		WHERE sp.[date] >= @DateFrom
		  AND (@ProdCode IS NULL OR sp.ProdCode = @ProdCode)
		  AND (@Branch  IS NULL OR sp.Branch  = @Branch)
	),
	seeds AS (
		-- Seed per produk/branch: EndBalance dari baris terakhir SEBELUM @DateFrom
		SELECT h.ProdCode, h.Branch,
			   Seed = ISNULL(x.BeginBalance,0) + ISNULL(x.QtyIn,0) - ISNULL(x.QtyOut,0)
		FROM (SELECT DISTINCT ProdCode, Branch FROM hist) h
		OUTER APPLY (
			SELECT TOP 1 s.BeginBalance, s.QtyIn, s.QtyOut
			FROM StockProduct s
			WHERE s.ProdCode = h.ProdCode
			  AND s.Branch   = h.Branch
			  AND s.[date]   < @DateFrom
			ORDER BY s.[date] DESC
		) x
	),
	base AS (
		SELECT h.ProdCode, h.Branch, h.[date],
			   rn    = ROW_NUMBER() OVER (PARTITION BY h.ProdCode, h.Branch ORDER BY h.[date]),
			   Delta = ISNULL(h.QtyIn,0) - ISNULL(h.QtyOut,0)
		FROM hist h
	),
	calc AS (
		SELECT b.[date], b.ProdCode, b.Branch,
			   NewBegin = ISNULL(s.Seed, 0)
						+ SUM(b.Delta) OVER (PARTITION BY b.ProdCode, b.Branch
											 ORDER BY b.rn ROWS UNBOUNDED PRECEDING)
						- b.Delta
		FROM base b
		LEFT JOIN seeds s
			ON  s.ProdCode = b.ProdCode
			AND s.Branch   = b.Branch
	)
	UPDATE sp
	SET sp.BeginBalance = c.NewBegin
	FROM StockProduct sp
	JOIN calc c
		ON  sp.ProdCode = c.ProdCode
		AND sp.Branch   = c.Branch
		AND sp.[date]   = c.[date];
END
