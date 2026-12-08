/*
    Menu: Transaction Pending
    Area: Employee
    Controller: TransactionPending

    Jalankan script ini di database SPK_SPOS_RESTO.
    Setelah dijalankan, user harus logout lalu login lagi supaya menu muncul
    (menu di-load ke session saat login).
*/

-- 1. Tambah menu di bawah Transaction List
IF NOT EXISTS (SELECT 1 FROM MntWebMenu WHERE MenuCode = '0201040000000000')
BEGIN
    INSERT INTO MntWebMenu
    (
        MenuCode,
        MenuProject,
        MenuLevel,
        MenuName,
        MenuUrl,
        MenuToolTip,
        Controller,
        Area,
        OperatorID,
        LastUpdate,
        ENTRYUSER,
        ENTRYDATE,
        MenuIcon,
        MenuRequest
    )
    VALUES
    (
        '0201040000000000',
        'TRANSACTION',
        2,
        'Transaction Pending',
        'Employee/TransactionPending',
        'Transaction Pending',
        'TransactionPending',
        'Employee',
        'admin',
        GETDATE(),
        'admin',
        GETDATE(),
        'ri ri-time-line',
        0
    );
END

-- 2. Akses menu
--    SuAd = 9 (full: read/create/edit/delete)
--    Emp  = 1 (read only, tombol Process/Delete tetap hanya muncul untuk SuAd)
--    Fana = 1 (read only)
IF NOT EXISTS (SELECT 1 FROM MntGroupAccess WHERE MenuCode = '0201040000000000' AND GroupCode = 'SuAd')
BEGIN
    INSERT INTO MntGroupAccess (MenuCode, GroupCode, frmName, ProjectName, Akses)
    VALUES ('0201040000000000', 'SuAd', 'Employee/TransactionPending', 'TRANSACTION', 9);
END

IF NOT EXISTS (SELECT 1 FROM MntGroupAccess WHERE MenuCode = '0201040000000000' AND GroupCode = 'Emp')
BEGIN
    INSERT INTO MntGroupAccess (MenuCode, GroupCode, frmName, ProjectName, Akses)
    VALUES ('0201040000000000', 'Emp', 'Employee/TransactionPending', 'TRANSACTION', 1);
END

IF NOT EXISTS (SELECT 1 FROM MntGroupAccess WHERE MenuCode = '0201040000000000' AND GroupCode = 'Fana')
BEGIN
    INSERT INTO MntGroupAccess (MenuCode, GroupCode, frmName, ProjectName, Akses)
    VALUES ('0201040000000000', 'Fana', 'Employee/TransactionPending', 'TRANSACTION', 1);
END
