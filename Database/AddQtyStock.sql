USE [SPK_SPOS_RESTO]
GO
/****** Object:  StoredProcedure [dbo].[AddQtyStock] ******/
SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

ALTER PROCEDURE [dbo].[AddQtyStock]
	@ProdCode varchar(6),
	@Qty decimal(18,2),
	@Branch VARCHAR(5),
	@Type int,--1 untuk qty out, 2 untuk qty in, 3 untuk adjustment
	@TransDate DATETIME = NULL,
	@ToBranch varchar(5)=null
AS
BEGIN
DECLARE @BeginBalance decimal;
SET @BeginBalance = 0;

-- Kalau TransDate tidak diisi, pakai tanggal hari ini (perilaku lama)
IF @TransDate IS NULL
	SET @TransDate = GETDATE();

-- Window tanggal transaksi (mulai jam 00:00 s/d sebelum hari berikutnya)
DECLARE @DateFrom DATETIME = CAST(@TransDate AS date);
DECLARE @DateTo   DATETIME = DATEADD(day, 1, CAST(@TransDate AS date));

	IF @Type = 1
	BEGIN
	--cek dulu ada atau engga stock nya di db
	IF NOT EXISTS (
		SELECT 1
		FROM StockProduct
		WHERE [date] >= @DateFrom
			AND [date] < @DateTo
			AND ProdCode = @ProdCode
			AND Branch = @Branch
	)
	BEGIN

		SELECT TOP 1
			@BeginBalance = isnull(BeginBalance,0)+isnull(QtyIn,0)-isnull(QtyOut,0)
		FROM StockProduct
		WHERE [date] < @DateFrom
			AND ProdCode = @ProdCode
			AND Branch = @Branch
		ORDER BY [date] DESC;

		INSERT INTO StockProduct values(@TransDate,@ProdCode,@Branch,'RIB',@BeginBalance,0,@Qty,0)
	END
	ELSE
	BEGIN
		UPDATE StockProduct set QtyOut=QtyOut+@Qty 
		where [date] >= @DateFrom
			AND [date] < @DateTo
			AND ProdCode = @ProdCode
			AND Branch = @Branch
		END
	END

	ELSE IF @Type=2
	BEGIN		
	--cek dulu ada atau engga stock nya di db
	IF NOT EXISTS (
		SELECT 1
		FROM StockProduct
		WHERE [date] >= @DateFrom
			AND [date] < @DateTo
			AND ProdCode = @ProdCode
			AND Branch = @Branch
	)
	BEGIN

		SELECT TOP 1
			@BeginBalance = isnull(BeginBalance,0)+isnull(QtyIn,0)-isnull(QtyOut,0)
		FROM StockProduct
		WHERE [date] < @DateFrom
			AND ProdCode = @ProdCode
			AND Branch = @Branch
		ORDER BY [date] DESC;

		INSERT INTO StockProduct values(@TransDate,@ProdCode,@Branch,'RIB',@BeginBalance,@Qty,0,0)
	END
	ELSE
		BEGIN
			UPDATE StockProduct set QtyIn=QtyIn+@Qty 
			where [date] >= @DateFrom
			  AND [date] < @DateTo
			  AND ProdCode = @ProdCode
			  AND Branch = @Branch
		END
	END
	ELSE IF @Type=3
	BEGIN		
	--cek dulu ada atau engga stock nya di db
	IF NOT EXISTS (
		SELECT 1
		FROM StockProduct
		WHERE [date] >= @DateFrom
			AND [date] < @DateTo
			AND ProdCode = @ProdCode
			AND Branch = @Branch
	)
	BEGIN

		SELECT TOP 1
			@BeginBalance = isnull(BeginBalance,0)+isnull(QtyIn,0)-isnull(QtyOut,0)
		FROM StockProduct
		WHERE [date] < @DateFrom
			AND ProdCode = @ProdCode
			AND Branch = @Branch
		ORDER BY [date] DESC;

		INSERT INTO StockProduct values(@TransDate,@ProdCode,@Branch,'RIB',@BeginBalance,0,0,@Qty)
	END
	ELSE
	BEGIN
			UPDATE StockProduct set QtyAdj=QtyAdj+@Qty 
			where [date] >= @DateFrom
			  AND [date] < @DateTo
			  AND ProdCode = @ProdCode
			  AND Branch = @Branch
			  END
		
	END
	ELSE IF @Type = 4          -- Stock Transfer: kurangi stok branch asal, tambah stok branch tujuan
	BEGIN
		-- Validasi: ToBranch wajib ada dan beda dengan branch asal
		IF @ToBranch IS NULL OR @ToBranch = @Branch
		BEGIN
			RAISERROR('Stock Transfer membutuhkan ToBranch yang berbeda dari branch asal.', 16, 1);
			RETURN;
		END

		BEGIN TRY
			BEGIN TRANSACTION;

			-- (1) STOK KELUAR di branch asal — pola persis @Type = 1
			IF NOT EXISTS (
				SELECT 1
				FROM StockProduct
				WHERE [date] >= @DateFrom AND [date] < @DateTo
					AND ProdCode = @ProdCode AND Branch = @Branch
			)
			BEGIN
				SELECT TOP 1
					@BeginBalance = ISNULL(BeginBalance,0) + ISNULL(QtyIn,0) - ISNULL(QtyOut,0)
				FROM StockProduct
				WHERE [date] < @DateFrom AND ProdCode = @ProdCode AND Branch = @Branch
				ORDER BY [date] DESC;

				INSERT INTO StockProduct VALUES (@TransDate, @ProdCode, @Branch, 'RIB', @BeginBalance, 0, @Qty, 0);
			END
			ELSE
			BEGIN
				UPDATE StockProduct SET QtyOut = QtyOut + @Qty
				WHERE [date] >= @DateFrom AND [date] < @DateTo
					AND ProdCode = @ProdCode AND Branch = @Branch;
			END

			-- RESET sebelum hitung branch tujuan (mencegah BeginBalance bocor dari blok asal)
			SET @BeginBalance = 0;

			-- (2) STOK MASUK di branch tujuan — pola persis @Type = 2
			IF NOT EXISTS (
				SELECT 1
				FROM StockProduct
				WHERE [date] >= @DateFrom AND [date] < @DateTo
					AND ProdCode = @ProdCode AND Branch = @ToBranch
			)
			BEGIN
				SELECT TOP 1
					@BeginBalance = ISNULL(BeginBalance,0) + ISNULL(QtyIn,0) - ISNULL(QtyOut,0)
				FROM StockProduct
				WHERE [date] < @DateFrom AND ProdCode = @ProdCode AND Branch = @ToBranch
				ORDER BY [date] DESC;

				INSERT INTO StockProduct VALUES (@TransDate, @ProdCode, @ToBranch, 'RIB', @BeginBalance, @Qty, 0, 0);
			END
			ELSE
			BEGIN
				UPDATE StockProduct SET QtyIn = QtyIn + @Qty
				WHERE [date] >= @DateFrom AND [date] < @DateTo
					AND ProdCode = @ProdCode AND Branch = @ToBranch;
			END

			COMMIT TRANSACTION;
		END TRY
		BEGIN CATCH
			IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
			THROW;
		END CATCH
	END

	-- ============================================================
	-- CASCADE RECALC BEGINBALANCE
	-- Setiap kali ada insert/update stok (termasuk backdate), hitung
	-- ulang BeginBalance SEMUA baris mulai tanggal tsb ke depan,
	-- supaya perubahan otomatis "mengalir" ke stok hari-hari berikutnya.
	-- Rumus rantai: Begin(N) = Begin(N-1) + QtyIn(N-1) - QtyOut(N-1)
	-- Catatan: QtyAdj tidak diikutkan, sama seperti rumus lama.
	-- Kalau mau QtyAdj ikut, ganti @Delta jadi:
	--   ISNULL(QtyIn,0) - ISNULL(QtyOut,0) + ISNULL(QtyAdj,0)
	-- (di blok base DAN di kedua SELECT seed di bawah)
	-- ============================================================
	BEGIN
		DECLARE @Seed1 decimal(18,2) = 0, @Seed2 decimal(18,2) = 0;

		-- Seed branch asal: saldo akhir baris terakhir SEBELUM tanggal yg disentuh
		SELECT TOP 1
			@Seed1 = ISNULL(BeginBalance,0) + ISNULL(QtyIn,0) - ISNULL(QtyOut,0)
		FROM StockProduct
		WHERE [date] < @DateFrom
			AND ProdCode = @ProdCode
			AND Branch = @Branch
		ORDER BY [date] DESC;
		SET @Seed1 = ISNULL(@Seed1, 0);

		-- Seed branch tujuan (hanya untuk transfer)
		IF @Type = 4
		BEGIN
			SELECT TOP 1
				@Seed2 = ISNULL(BeginBalance,0) + ISNULL(QtyIn,0) - ISNULL(QtyOut,0)
			FROM StockProduct
			WHERE [date] < @DateFrom
				AND ProdCode = @ProdCode
				AND Branch = @ToBranch
			ORDER BY [date] DESC;
			SET @Seed2 = ISNULL(@Seed2, 0);
		END

		;WITH base AS (
			SELECT sp.[date],
				   sp.Branch,
				   rn    = ROW_NUMBER() OVER (PARTITION BY sp.Branch ORDER BY sp.[date]),
				   Delta = ISNULL(sp.QtyIn,0) - ISNULL(sp.QtyOut,0)
			FROM StockProduct sp
			WHERE sp.ProdCode = @ProdCode
			  AND sp.[date]  >= @DateFrom
			  AND ( (@Type = 4 AND sp.Branch IN (@Branch, @ToBranch))
				 OR (@Type <> 4 AND sp.Branch = @Branch) )
		),
		calc AS (
			SELECT [date],
				   Branch,
				   rn,
				   NewBegin = CASE Branch WHEN @Branch THEN @Seed1 ELSE @Seed2 END
							+ SUM(Delta) OVER (PARTITION BY Branch ORDER BY rn ROWS UNBOUNDED PRECEDING)
							- Delta
			FROM base
		)
		UPDATE sp
		SET sp.BeginBalance = calc.NewBegin
		FROM StockProduct sp
		JOIN calc c
			ON  sp.ProdCode = @ProdCode
			AND sp.Branch   = c.Branch
			AND sp.[date]   = c.[date];
	END
END
