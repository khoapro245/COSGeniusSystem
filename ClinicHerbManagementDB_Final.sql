-- =============================================================================
-- Database: ClinicHerbManagementDB (Extracted directly from SQL Server)
-- Generated: 2026-11-26 12:14:49
-- Total Tables: 50 (49 domain tables + __GeniusSchemaMigration; excluded sysdiagrams)
-- =============================================================================

CREATE TABLE [dbo].[__GeniusSchemaMigration] (
    [MigrationID] varchar(100) NOT NULL,
    [AppliedAtUtc] datetime2(3) NOT NULL CONSTRAINT [DF____GeniusS__Appli__2A164134] DEFAULT (sysutcdatetime()),
    CONSTRAINT [PK____Genius__E5D3571B4692B52E] PRIMARY KEY ([MigrationID])
);

CREATE TABLE [dbo].[AuditDetail] (
    [AuditDetailID] int IDENTITY(1, 1) NOT NULL,
    [AuditID] int NOT NULL,
    [BatchID] int NOT NULL,
    [SystemQuantity] decimal(12, 2) NOT NULL,
    [ActualQuantity] decimal(12, 2) NOT NULL,
    [Discrepancy] AS ([ActualQuantity]-[SystemQuantity]),
    [Reason] nvarchar(255) NULL,
    CONSTRAINT [PK__AuditDet__1E1C703D8D2FD723] PRIMARY KEY ([AuditDetailID])
);

CREATE TABLE [dbo].[Batch] (
    [BatchID] int IDENTITY(1, 1) NOT NULL,
    [BatchNumber] varchar(50) NOT NULL,
    [HerbID] int NOT NULL,
    [WarehouseID] int NOT NULL,
    [ImportDate] datetime NOT NULL CONSTRAINT [DF__Batch__ImportDat__2B0A656D] DEFAULT (getdate()),
    [ExpiryDate] date NOT NULL,
    [OriginalQuantity] decimal(18, 6) NOT NULL,
    [CurrentQuantity] decimal(18, 6) NOT NULL,
    [UnitCost] decimal(18, 2) NOT NULL,
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF__Batch__Status__2BFE89A6] DEFAULT (N'Đạt chuẩn'),
    [StorageLocationId] int NULL,
    [Location] nvarchar(255) NULL,
    [SupplierBatchCode] nvarchar(50) NULL,
    CONSTRAINT [UQ__Batch__F869ED6D743A571E] UNIQUE ([BatchNumber]),
    CONSTRAINT [PK__Batch__5D55CE38790A13E9] PRIMARY KEY ([BatchID]),
    CONSTRAINT [CK_BatchNonnegativeV2] CHECK ([CurrentQuantity]>=(0))
);

CREATE TABLE [dbo].[DispenseDetail] (
    [DispenseDetailID] int IDENTITY(1, 1) NOT NULL,
    [DispenseID] int NOT NULL,
    [BatchID] int NOT NULL,
    [HerbID] int NOT NULL,
    [QuantityTaken] decimal(18, 3) NOT NULL,
    [HerbOutboundDetailID] int NULL,
    CONSTRAINT [UQ_C2_DispenseBatch] UNIQUE ([DispenseID], [BatchID]),
    CONSTRAINT [PK_C2_DispenseDetail] PRIMARY KEY ([DispenseDetailID]),
    CONSTRAINT [CK_C2_DispenseQty] CHECK ([QuantityTaken]>(0))
);

CREATE TABLE [dbo].[Disposal] (
    [DisposalID] int IDENTITY(1, 1) NOT NULL,
    [DisposalCode] varchar(50) NOT NULL,
    [WarehouseID] int NOT NULL,
    [CreatedBy] int NOT NULL,
    [DisposalDate] datetime NOT NULL CONSTRAINT [DF__Disposal__Dispos__2CF2ADDF] DEFAULT (getdate()),
    [Reason] nvarchar(500) NOT NULL,
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF__Disposal__Status__2DE6D218] DEFAULT (N'Chờ phê duyệt'),
    CONSTRAINT [UQ__Disposal__68D7C973D6FD160B] UNIQUE ([DisposalCode]),
    CONSTRAINT [PK__Disposal__206044C3A670E09A] PRIMARY KEY ([DisposalID])
);

CREATE TABLE [dbo].[DisposalDetail] (
    [DisposalDetailID] int IDENTITY(1, 1) NOT NULL,
    [DisposalID] int NOT NULL,
    [BatchID] int NOT NULL,
    [DisposalQuantity] decimal(12, 2) NOT NULL,
    [Notes] nvarchar(255) NULL,
    CONSTRAINT [PK__Disposal__DFE713E66D93D0A4] PRIMARY KEY ([DisposalDetailID])
);

CREATE TABLE [dbo].[Doctor] (
    [DoctorID] int IDENTITY(1, 1) NOT NULL,
    [UserID] int NULL,
    [FullName] nvarchar(150) NOT NULL,
    [Specialization] nvarchar(150) NULL,
    [LicenseNumber] varchar(50) NULL,
    [Phone] varchar(20) NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF__Doctor__IsActive__2EDAF651] DEFAULT ((1)),
    CONSTRAINT [UQ__Doctor__1788CCAD4F846B80] UNIQUE ([UserID]),
    CONSTRAINT [PK__Doctor__2DC00EDF2393D97C] PRIMARY KEY ([DoctorID])
);

CREATE TABLE [dbo].[ExaminationQueueCounter] (
    [BusinessDate] date NOT NULL,
    [LastNumber] int NOT NULL,
    CONSTRAINT [PK_C2_QueueCounter] PRIMARY KEY ([BusinessDate]),
    CONSTRAINT [CK_C2_QueueCounter] CHECK ([LastNumber]>(0))
);

CREATE TABLE [dbo].[ExaminationRegistration] (
    [RegistrationID] int IDENTITY(1, 1) NOT NULL,
    [RegistrationCode] AS ('KCB'+CONVERT([varchar](20),[RegistrationID])) PERSISTED,
    [PatientID] int NOT NULL,
    [DoctorID] int NOT NULL,
    [RegisteredBy] int NOT NULL,
    [RegisteredAt] datetime2(3) NOT NULL CONSTRAINT [DF_C2_RegAt] DEFAULT (sysutcdatetime()),
    [BusinessDate] date NOT NULL,
    [QueueNumber] int NOT NULL,
    [IsPriority] bit NOT NULL CONSTRAINT [DF_C2_Priority] DEFAULT ((0)),
    [ContactID] int NULL,
    [Symptoms] nvarchar(MAX) NULL,
    [Note] nvarchar(MAX) NULL,
    [Status] varchar(20) NOT NULL CONSTRAINT [DF_C2_RegStatus] DEFAULT ('WAITING'),
    [StartedAt] datetime2(3) NULL,
    [CompletedAt] datetime2(3) NULL,
    [CancelledAt] datetime2(3) NULL,
    [UpdatedAt] datetime2(3) NULL,
    [RowVersion] timestamp NOT NULL,
    [Session] varchar(10) NOT NULL CONSTRAINT [DF_RegSession] DEFAULT ('UNKNOWN'),
    CONSTRAINT [UQ_C2_Queue] UNIQUE ([BusinessDate], [QueueNumber]),
    CONSTRAINT [PK_C2_Registration] PRIMARY KEY ([RegistrationID]),
    CONSTRAINT [CK_C2_Queue] CHECK ([QueueNumber]>(0)),
    CONSTRAINT [CK_C2_RegStatus] CHECK ([Status]='EXPIRED' OR [Status]='CANCELLED' OR [Status]='COMPLETED' OR [Status]='IN_PROGRESS' OR [Status]='WAITING'),
    CONSTRAINT [CK_C2_RegTimeOrder] CHECK (([StartedAt] IS NULL OR [StartedAt]>=[RegisteredAt]) AND ([CompletedAt] IS NULL OR [CompletedAt]>=[StartedAt]) AND ([CancelledAt] IS NULL OR [CancelledAt]>=[RegisteredAt])),
    CONSTRAINT [CK_C2_RegTimes] CHECK (([Status]='EXPIRED' OR [Status]='WAITING') AND [StartedAt] IS NULL AND [CompletedAt] IS NULL AND [CancelledAt] IS NULL OR [Status]='IN_PROGRESS' AND [StartedAt] IS NOT NULL AND [CompletedAt] IS NULL AND [CancelledAt] IS NULL OR [Status]='COMPLETED' AND [StartedAt] IS NOT NULL AND [CompletedAt] IS NOT NULL AND [CancelledAt] IS NULL OR [Status]='CANCELLED' AND [CancelledAt] IS NOT NULL AND [CompletedAt] IS NULL),
    CONSTRAINT [CK_RegSession] CHECK ([Session]='UNKNOWN' OR [Session]='AFTERNOON' OR [Session]='MORNING')
);

CREATE TABLE [dbo].[GoodsReceipt] (
    [ReceiptID] int IDENTITY(1, 1) NOT NULL,
    [ReceiptCode] varchar(50) NOT NULL,
    [POID] int NULL,
    [WarehouseID] int NOT NULL,
    [ReceivedBy] int NOT NULL,
    [ReceiptDate] datetime NOT NULL CONSTRAINT [DF__GoodsRece__Recei__339FAB6E] DEFAULT (getdate()),
    [TotalCost] decimal(18, 2) NOT NULL CONSTRAINT [DF__GoodsRece__Total__3493CFA7] DEFAULT ((0)),
    [Note] nvarchar(255) NULL,
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF_GoodsReceipt_Status] DEFAULT ('PENDING_APPROVAL'),
    [DriverName] nvarchar(100) NULL,
    [VehicleNumber] nvarchar(50) NULL,
    [DocumentUrl] nvarchar(500) NULL,
    CONSTRAINT [UQ__GoodsRec__1AB76D0080863D26] UNIQUE ([ReceiptCode]),
    CONSTRAINT [PK__GoodsRec__CC08C4003E746782] PRIMARY KEY ([ReceiptID])
);

CREATE TABLE [dbo].[Herb] (
    [HerbID] int IDENTITY(1, 1) NOT NULL,
    [HerbCode] varchar(50) NOT NULL,
    [ScientificName] nvarchar(200) NULL,
    [CommonName] nvarchar(150) NOT NULL,
    [Unit] nvarchar(30) NOT NULL,
    [TasteProperties] nvarchar(255) NULL,
    [StandardPrice] decimal(18, 2) NOT NULL CONSTRAINT [DF__Herb__StandardPr__3587F3E0] DEFAULT ((0)),
    [MinThreshold] decimal(12, 2) NOT NULL CONSTRAINT [DF__Herb__MinThresho__367C1819] DEFAULT ((0)),
    [IsActive] bit NOT NULL CONSTRAINT [DF__Herb__IsActive__37703C52] DEFAULT ((1)),
    [IsColdStorageRequired] bit NOT NULL CONSTRAINT [DF_Herb_IsColdStorageRequired] DEFAULT ((0)),
    [LastImportPrice] decimal(18, 2) NULL,
    CONSTRAINT [UQ__Herb__A7FAC81B6379EF17] UNIQUE ([HerbCode]),
    CONSTRAINT [PK__Herb__086A075834D8A2E3] PRIMARY KEY ([HerbID])
);

CREATE TABLE [dbo].[HerbalFormula] (
    [HerbalFormulaID] int IDENTITY(1, 1) NOT NULL,
    [FormulaCode] AS ('CT'+CONVERT([varchar](20),[HerbalFormulaID])) PERSISTED,
    [FormulaName] nvarchar(150) NOT NULL,
    [UsageInstructions] nvarchar(MAX) NULL,
    [IntendedUse] nvarchar(MAX) NULL,
    [Status] varchar(20) NOT NULL CONSTRAINT [DF_C2_FormulaStatus] DEFAULT ('DRAFT'),
    [ProposedByDoctorID] int NOT NULL,
    [SubmittedAt] datetime2(3) NULL,
    [ReviewedBy] int NULL,
    [ReviewedAt] datetime2(3) NULL,
    [ReviewNote] nvarchar(MAX) NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF_C2_FormulaActive] DEFAULT ((1)),
    [CreatedAt] datetime2(3) NOT NULL CONSTRAINT [DF_C2_FormulaAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] datetime2(3) NULL,
    [RowVersion] timestamp NOT NULL,
    CONSTRAINT [PK_C2_HerbalFormula] PRIMARY KEY ([HerbalFormulaID]),
    CONSTRAINT [CK_C2_FormulaName] CHECK (len(ltrim(rtrim([FormulaName])))>(0)),
    CONSTRAINT [CK_C2_FormulaReview] CHECK (([Status]='DRAFT' OR [SubmittedAt] IS NOT NULL) AND (NOT ([Status]='REJECTED' OR [Status]='APPROVED') OR [ReviewedBy] IS NOT NULL AND [ReviewedAt] IS NOT NULL) AND ([ReviewedAt] IS NULL OR [SubmittedAt] IS NULL OR [ReviewedAt]>=[SubmittedAt])),
    CONSTRAINT [CK_C2_FormulaStatus] CHECK ([Status]='REJECTED' OR [Status]='APPROVED' OR [Status]='PENDING' OR [Status]='DRAFT')
);

CREATE TABLE [dbo].[HerbalFormulaDetail] (
    [HerbalFormulaDetailID] int IDENTITY(1, 1) NOT NULL,
    [HerbalFormulaID] int NOT NULL,
    [HerbID] int NOT NULL,
    [DosagePerDose] decimal(18, 3) NOT NULL,
    [RoleInFormula] nvarchar(50) NULL,
    [Note] nvarchar(255) NULL,
    CONSTRAINT [UQ_C2_FormulaHerb] UNIQUE ([HerbalFormulaID], [HerbID]),
    CONSTRAINT [PK_C2_HerbalFormulaDetail] PRIMARY KEY ([HerbalFormulaDetailID]),
    CONSTRAINT [CK_C2_FormulaDose] CHECK ([DosagePerDose]>(0))
);

CREATE TABLE [dbo].[HerbalPrescription] (
    [PrescriptionID] int IDENTITY(1, 1) NOT NULL,
    [PrescriptionCode] AS ('DT'+CONVERT([varchar](20),[PrescriptionID])) PERSISTED,
    [RecordID] int NOT NULL,
    [SourceHerbalFormulaID] int NULL,
    [PrescriptionName] nvarchar(150) NULL,
    [TotalDoses] int NOT NULL,
    [DosageDays] int NULL,
    [UsageInstructions] nvarchar(MAX) NULL,
    [Note] nvarchar(MAX) NULL,
    [Status] varchar(20) NOT NULL CONSTRAINT [DF_C2_RxStatus] DEFAULT ('DRAFT'),
    [CreatedBy] int NOT NULL,
    [SentAt] datetime2(3) NULL,
    [CreatedAt] datetime2(3) NOT NULL CONSTRAINT [DF_C2_RxAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] datetime2(3) NULL,
    [RowVersion] timestamp NOT NULL,
    CONSTRAINT [PK_C2_HerbalPrescription] PRIMARY KEY ([PrescriptionID]),
    CONSTRAINT [CK_C2_RxDoses] CHECK ([TotalDoses]>(0) AND ([DosageDays] IS NULL OR [DosageDays]>(0))),
    CONSTRAINT [CK_C2_RxSent] CHECK (NOT ([Status]='DISPENSED' OR [Status]='SENT') OR [SentAt] IS NOT NULL),
    CONSTRAINT [CK_C2_RxStatus] CHECK ([Status]='CANCELLED' OR [Status]='DISPENSED' OR [Status]='SENT' OR [Status]='DRAFT')
);

CREATE TABLE [dbo].[HerbalPrescriptionDetail] (
    [PrescriptionDetailID] int IDENTITY(1, 1) NOT NULL,
    [PrescriptionID] int NOT NULL,
    [HerbID] int NOT NULL,
    [HerbNameSnapshot] nvarchar(150) NOT NULL,
    [DosagePerDose] decimal(18, 3) NOT NULL,
    [RoleInFormula] nvarchar(50) NULL,
    [Note] nvarchar(255) NULL,
    CONSTRAINT [UQ_C2_RxHerb] UNIQUE ([PrescriptionID], [HerbID]),
    CONSTRAINT [PK_C2_HerbalPrescriptionDetail] PRIMARY KEY ([PrescriptionDetailID]),
    CONSTRAINT [CK_C2_RxDose] CHECK ([DosagePerDose]>(0))
);

CREATE TABLE [dbo].[HerbOutbound] (
    [HerbOutboundID] int IDENTITY(1, 1) NOT NULL,
    [OutboundCode] varchar(50) NOT NULL,
    [HerbRequisitionID] int NOT NULL,
    [PrescriptionID] int NULL,
    [WarehouseID] int NOT NULL,
    [IssuedBy] int NOT NULL,
    [IssuedAt] datetime2(3) NOT NULL,
    [ReceivedBy] int NULL,
    [ReceivedAt] datetime2(3) NULL,
    [ReceiptStatus] varchar(20) NOT NULL,
    [Note] nvarchar(1000) NULL,
    [RowVersion] timestamp NOT NULL,
    CONSTRAINT [PK_HL_HerbOutbound] PRIMARY KEY ([HerbOutboundID]),
    CONSTRAINT [CK_HL_HerbOutbound_Code] CHECK (len(ltrim(rtrim([OutboundCode])))>(0)),
    CONSTRAINT [CK_HL_HerbOutbound_Receipt] CHECK ([ReceiptStatus]='PENDING' AND [ReceivedBy] IS NULL AND [ReceivedAt] IS NULL OR ([ReceiptStatus]='RESOLVED' OR [ReceiptStatus]='DISCREPANCY' OR [ReceiptStatus]='MATCHED') AND [ReceivedBy] IS NOT NULL AND [ReceivedAt] IS NOT NULL AND [ReceivedAt]>=[IssuedAt])
);

CREATE TABLE [dbo].[HerbOutboundDemand] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [OutboundDetailId] int NOT NULL,
    [RequisitionDetailId] int NOT NULL,
    [QuantityGrams] decimal(13, 3) NOT NULL,
    CONSTRAINT [UQ_HerbOutboundDemand] UNIQUE ([OutboundDetailId], [RequisitionDetailId]),
    CONSTRAINT [PK__HerbOutb__3214EC07E3E13852] PRIMARY KEY ([Id]),
    CONSTRAINT [CK__HerbOutbo__Quant__4F12BBB9] CHECK ([QuantityGrams]>(0))
);

CREATE TABLE [dbo].[HerbOutboundDetail] (
    [HerbOutboundDetailID] int IDENTITY(1, 1) NOT NULL,
    [HerbOutboundID] int NOT NULL,
    [HerbRequisitionID] int NOT NULL,
    [PrescriptionID] int NULL,
    [WarehouseID] int NOT NULL,
    [HerbRequisitionDetailID] int NULL,
    [HerbID] int NOT NULL,
    [BatchID] int NOT NULL,
    [IssuedQuantity] decimal(13, 3) NOT NULL,
    [ReceivedQuantity] decimal(13, 3) NULL,
    [ReceivedBy] int NULL,
    [ReceivedAt] datetime2(3) NULL,
    [StorageLocationId] int NULL,
    [LocationSnapshot] nvarchar(100) NULL,
    CONSTRAINT [PK_HL_HerbOutboundDetail] PRIMARY KEY ([HerbOutboundDetailID]),
    CONSTRAINT [CK_HL_HerbOutboundDetail_Quantity] CHECK ([IssuedQuantity]>(0)),
    CONSTRAINT [CK_ReceivedQuantityV2] CHECK ([ReceivedQuantity] IS NULL OR [ReceivedQuantity]>=(0))
);

CREATE TABLE [dbo].[HerbReceiptDiscrepancy] (
    [HerbReceiptDiscrepancyID] int IDENTITY(1, 1) NOT NULL,
    [ReportCode] varchar(50) NOT NULL,
    [HerbOutboundID] int NOT NULL,
    [ReportedBy] int NOT NULL,
    [ReportedAt] datetime2(3) NOT NULL,
    [Content] nvarchar(2000) NOT NULL,
    [Status] varchar(20) NOT NULL,
    [ResolvedBy] int NULL,
    [ResolvedAt] datetime2(3) NULL,
    [Resolution] nvarchar(2000) NULL,
    [RowVersion] timestamp NOT NULL,
    CONSTRAINT [PK_HL_HerbReceiptDiscrepancy] PRIMARY KEY ([HerbReceiptDiscrepancyID]),
    CONSTRAINT [CK_HL_HerbReceiptDiscrepancy_Code] CHECK (len(ltrim(rtrim([ReportCode])))>(0)),
    CONSTRAINT [CK_HL_HerbReceiptDiscrepancy_Content] CHECK (len(ltrim(rtrim([Content])))>(0)),
    CONSTRAINT [CK_HL_HerbReceiptDiscrepancy_Resolution] CHECK ([Status]='OPEN' AND [ResolvedBy] IS NULL AND [ResolvedAt] IS NULL AND [Resolution] IS NULL OR ([Status]='REJECTED' OR [Status]='RESOLVED') AND [ResolvedBy] IS NOT NULL AND [ResolvedAt] IS NOT NULL AND [ResolvedAt]>=[ReportedAt] AND [Resolution] IS NOT NULL AND len(ltrim(rtrim([Resolution])))>(0)),
    CONSTRAINT [CK_HL_HerbReceiptDiscrepancy_State] CHECK ([Status]='REJECTED' OR [Status]='RESOLVED' OR [Status]='OPEN')
);

CREATE TABLE [dbo].[HerbReceiptDiscrepancyDetail] (
    [HerbReceiptDiscrepancyDetailID] int IDENTITY(1, 1) NOT NULL,
    [HerbReceiptDiscrepancyID] int NOT NULL,
    [HerbOutboundID] int NOT NULL,
    [HerbOutboundDetailID] int NOT NULL,
    [ExpectedQuantity] decimal(13, 3) NOT NULL,
    [ReceivedQuantity] decimal(13, 3) NOT NULL,
    [DifferenceQuantity] AS ([ReceivedQuantity]-[ExpectedQuantity]) PERSISTED,
    [Reason] nvarchar(1000) NOT NULL,
    CONSTRAINT [PK_HL_HerbReceiptDiscrepancyDetail] PRIMARY KEY ([HerbReceiptDiscrepancyDetailID]),
    CONSTRAINT [CK_HL_HerbReceiptDiscrepancyDetail_Quantity] CHECK ([ExpectedQuantity]>(0) AND [ReceivedQuantity]>=(0) AND [ReceivedQuantity]<>[ExpectedQuantity]),
    CONSTRAINT [CK_HL_HerbReceiptDiscrepancyDetail_Reason] CHECK (len(ltrim(rtrim([Reason])))>(0))
);

CREATE TABLE [dbo].[HerbRequisition] (
    [HerbRequisitionID] int IDENTITY(1, 1) NOT NULL,
    [RequisitionCode] varchar(50) NOT NULL,
    [PrescriptionID] int NULL,
    [WarehouseID] int NOT NULL,
    [RequestedBy] int NOT NULL,
    [RequestedAt] datetime2(3) NOT NULL,
    [Status] varchar(20) NOT NULL,
    [Note] nvarchar(1000) NULL,
    [ClosedBy] int NULL,
    [ClosedAt] datetime2(3) NULL,
    [ClosureReason] nvarchar(1000) NULL,
    [RowVersion] timestamp NOT NULL,
    [ReceivedBy] int NULL,
    [ReceivedAt] datetime2(3) NULL,
    [IssuedBy] int NULL,
    [IssuedAt] datetime2(3) NULL,
    CONSTRAINT [PK_HL_HerbRequisition] PRIMARY KEY ([HerbRequisitionID]),
    CONSTRAINT [CK_HL_HerbRequisition_Code] CHECK (len(ltrim(rtrim([RequisitionCode])))>(0)),
    CONSTRAINT [CK_HL_RequisitionClosureV2] CHECK (([Status]='REJECTED' OR [Status]='CANCELLED') AND [ClosedBy] IS NOT NULL AND [ClosedAt] IS NOT NULL AND nullif(ltrim(rtrim([ClosureReason])),'') IS NOT NULL OR NOT ([Status]='REJECTED' OR [Status]='CANCELLED') AND [ClosedBy] IS NULL AND [ClosedAt] IS NULL AND [ClosureReason] IS NULL),
    CONSTRAINT [CK_HL_RequisitionStateV2] CHECK ([Status]='REJECTED' OR [Status]='CANCELLED' OR [Status]='COMPLETED' OR [Status]='DISCREPANCY' OR [Status]='RECEIVED' OR [Status]='ISSUED' OR [Status]='REQUESTED')
);

CREATE TABLE [dbo].[HerbRequisitionDetail] (
    [HerbRequisitionDetailID] int IDENTITY(1, 1) NOT NULL,
    [HerbRequisitionID] int NOT NULL,
    [PrescriptionID] int NOT NULL,
    [PrescriptionDetailID] int NOT NULL,
    [HerbID] int NOT NULL,
    [RequestedQuantity] decimal(13, 3) NOT NULL,
    [UnitSnapshot] nvarchar(30) NOT NULL,
    CONSTRAINT [PK_HL_HerbRequisitionDetail] PRIMARY KEY ([HerbRequisitionDetailID]),
    CONSTRAINT [CK_HL_HerbRequisitionDetail_Quantity] CHECK ([RequestedQuantity]>(0)),
    CONSTRAINT [CK_HL_HerbRequisitionDetail_Unit] CHECK (len(ltrim(rtrim([UnitSnapshot])))>(0))
);

CREATE TABLE [dbo].[HerbRequisitionPrescription] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [RequestId] int NOT NULL,
    [PrescriptionId] int NOT NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF__HerbRequi__IsAct__3D2915A8] DEFAULT ((1)),
    [CompletedBy] int NULL,
    [CompletedAt] datetime2(3) NULL,
    CONSTRAINT [UQ_HerbRequisitionPrescription] UNIQUE ([RequestId], [PrescriptionId]),
    CONSTRAINT [PK__HerbRequ__3214EC07FC8A87EB] PRIMARY KEY ([Id])
);

CREATE TABLE [dbo].[ImportRequest] (
    [RequestID] int IDENTITY(1, 1) NOT NULL,
    [RequestCode] varchar(50) NOT NULL,
    [RequestedBy] int NOT NULL,
    [RequestDate] datetime NOT NULL CONSTRAINT [DF__ImportReq__Reque__3E1D39E1] DEFAULT (getdate()),
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF__ImportReq__Statu__3F115E1A] DEFAULT (N'Chờ duyệt'),
    [Reason] nvarchar(255) NULL,
    CONSTRAINT [UQ__ImportRe__CBAB82F6FB3BFC63] UNIQUE ([RequestCode]),
    CONSTRAINT [PK__ImportRe__33A8519AE3E34647] PRIMARY KEY ([RequestID])
);

CREATE TABLE [dbo].[ImportRequestDetail] (
    [RequestDetailID] int IDENTITY(1, 1) NOT NULL,
    [RequestID] int NOT NULL,
    [HerbID] int NOT NULL,
    [RequestedQuantity] decimal(12, 2) NOT NULL,
    [Note] nvarchar(255) NULL,
    CONSTRAINT [PK__ImportRe__DC528B7033860EF7] PRIMARY KEY ([RequestDetailID])
);

CREATE TABLE [dbo].[InventoryAudit] (
    [AuditID] int IDENTITY(1, 1) NOT NULL,
    [AuditCode] varchar(50) NOT NULL,
    [WarehouseID] int NOT NULL,
    [AuditedBy] int NOT NULL,
    [AuditDate] datetime NOT NULL CONSTRAINT [DF__Inventory__Audit__40058253] DEFAULT (getdate()),
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF__Inventory__Statu__40F9A68C] DEFAULT (N'Đang kiểm kê'),
    [Note] nvarchar(MAX) NULL,
    CONSTRAINT [UQ__Inventor__EAFB17CEAB4DDE9A] UNIQUE ([AuditCode]),
    CONSTRAINT [PK__Inventor__A17F23B86D895601] PRIMARY KEY ([AuditID])
);

CREATE TABLE [dbo].[Invoice] (
    [InvoiceID] int IDENTITY(1, 1) NOT NULL,
    [InvoiceCode] AS ('HD'+CONVERT([varchar](20),[InvoiceID])) PERSISTED,
    [RecordID] int NOT NULL,
    [CashierID] int NULL,
    [TotalAmount] decimal(18, 2) NOT NULL CONSTRAINT [DF_C2_InvoiceTotal] DEFAULT ((0)),
    [Discount] decimal(18, 2) NOT NULL CONSTRAINT [DF_C2_InvoiceDiscount] DEFAULT ((0)),
    [FinalAmount] decimal(18, 2) NOT NULL CONSTRAINT [DF_C2_InvoiceFinal] DEFAULT ((0)),
    [PaymentMethod] nvarchar(50) NOT NULL CONSTRAINT [DF_C2_InvoiceMethod] DEFAULT (N'Tiền mặt'),
    [PaymentStatus] nvarchar(50) NOT NULL CONSTRAINT [DF_C2_InvoiceStatus] DEFAULT (N'Chưa thanh toán'),
    [IssuedDate] datetime2(3) NOT NULL CONSTRAINT [DF_C2_InvoiceDate] DEFAULT (sysutcdatetime()),
    [RowVersion] timestamp NOT NULL,
    [PaidAt] datetime2(7) NULL,
    [CancelledAt] datetime2(7) NULL,
    [CancelledBy] int NULL,
    [CancellationReason] nvarchar(500) NULL,
    [PatientNameSnapshot] nvarchar(150) NULL,
    [PatientCodeSnapshot] nvarchar(50) NULL,
    [PhoneSnapshot] nvarchar(30) NULL,
    [DoctorNameSnapshot] nvarchar(150) NULL,
    [CashierNameSnapshot] nvarchar(150) NULL,
    [ExamDateSnapshot] datetime2(7) NULL,
    CONSTRAINT [PK_C2_Invoice] PRIMARY KEY ([InvoiceID]),
    CONSTRAINT [CK_C2_InvoiceAmounts] CHECK ([TotalAmount]>=(0) AND [Discount]>=(0) AND [Discount]<=[TotalAmount] AND [FinalAmount]=([TotalAmount]-[Discount]))
);

CREATE TABLE [dbo].[InvoiceDetail] (
    [InvoiceDetailID] int IDENTITY(1, 1) NOT NULL,
    [InvoiceID] int NOT NULL,
    [ItemType] varchar(20) NOT NULL,
    [PrescriptionID] int NULL,
    [PlanDetailID] int NULL,
    [ItemName] nvarchar(150) NOT NULL,
    [Quantity] decimal(10, 2) NOT NULL,
    [UnitPrice] decimal(18, 2) NOT NULL,
    [SubTotal] AS ([Quantity]*[UnitPrice]),
    [SourceKey] nvarchar(100) NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF_Cashier_LineActive] DEFAULT ((1)),
    [TreatmentTypeSnapshot] nvarchar(20) NULL,
    [UnitSnapshot] nvarchar(50) NULL,
    [IngredientsJson] nvarchar(MAX) NULL,
    CONSTRAINT [PK_C2_InvoiceDetail] PRIMARY KEY ([InvoiceDetailID]),
    CONSTRAINT [CK_C2_InvoiceDetailPrice] CHECK ([Quantity]>(0) AND [UnitPrice]>=(0)),
    CONSTRAINT [CK_C2_InvoiceDetailType] CHECK ([ItemType]='HERB_REMEDY' AND [PrescriptionID] IS NOT NULL AND [PlanDetailID] IS NULL OR [ItemType]='SERVICE' AND [PlanDetailID] IS NOT NULL AND [PrescriptionID] IS NULL)
);

CREATE TABLE [dbo].[MedicalRecord] (
    [RecordID] int IDENTITY(1, 1) NOT NULL,
    [RegistrationID] int NOT NULL,
    [PatientID] int NOT NULL,
    [DoctorID] int NOT NULL,
    [ExamDate] datetime2(3) NOT NULL CONSTRAINT [DF_C2_ExamDate] DEFAULT (sysutcdatetime()),
    [Status] varchar(20) NOT NULL CONSTRAINT [DF_C2_RecordStatus] DEFAULT ('IN_PROGRESS'),
    [Symptoms] nvarchar(MAX) NULL,
    [PreliminaryDiagnosis] nvarchar(500) NULL,
    [FinalDiagnosis] nvarchar(500) NULL,
    [DoctorAdvice] nvarchar(MAX) NULL,
    [PulseRate] smallint NULL,
    [Temperature] decimal(4, 1) NULL,
    [RespiratoryRate] smallint NULL,
    [HeightCm] decimal(6, 2) NULL,
    [WeightKg] decimal(6, 2) NULL,
    [SpO2] decimal(5, 2) NULL,
    [Inspection] nvarchar(MAX) NULL,
    [ListeningSmelling] nvarchar(MAX) NULL,
    [Inquiry] nvarchar(MAX) NULL,
    [Palpation] nvarchar(MAX) NULL,
    [FourExaminationSummary] nvarchar(MAX) NULL,
    [SyndromeDifferentiation] nvarchar(MAX) NULL,
    [TraditionalDiagnosis] nvarchar(MAX) NULL,
    [ICDCode] varchar(20) NULL,
    [ICDDescription] nvarchar(500) NULL,
    [AllergyNoteSnapshot] nvarchar(MAX) NULL,
    [CompletedAt] datetime2(3) NULL,
    [UpdatedAt] datetime2(3) NULL,
    [RowVersion] timestamp NOT NULL,
    CONSTRAINT [UQ_C2_Record_Reg] UNIQUE ([RegistrationID]),
    CONSTRAINT [PK_C2_MedicalRecord] PRIMARY KEY ([RecordID]),
    CONSTRAINT [CK_C2_RecordComplete] CHECK ([Status]='IN_PROGRESS' AND [CompletedAt] IS NULL OR [Status]='COMPLETED' AND [CompletedAt] IS NOT NULL AND [CompletedAt]>=[ExamDate] AND [FinalDiagnosis] IS NOT NULL AND len(ltrim(rtrim([FinalDiagnosis])))>(0)),
    CONSTRAINT [CK_C2_RecordStatus] CHECK ([Status]='COMPLETED' OR [Status]='IN_PROGRESS'),
    CONSTRAINT [CK_C2_Vitals] CHECK (([PulseRate] IS NULL OR [PulseRate]>(0)) AND ([Temperature] IS NULL OR [Temperature]>(0)) AND ([RespiratoryRate] IS NULL OR [RespiratoryRate]>(0)) AND ([HeightCm] IS NULL OR [HeightCm]>(0)) AND ([WeightKg] IS NULL OR [WeightKg]>(0)) AND ([SpO2] IS NULL OR [SpO2]>=(0) AND [SpO2]<=(100)))
);

CREATE TABLE [dbo].[MedicineDispense] (
    [DispenseID] int IDENTITY(1, 1) NOT NULL,
    [DispenseCode] AS ('BT'+CONVERT([varchar](20),[DispenseID])) PERSISTED,
    [PrescriptionID] int NOT NULL,
    [WarehouseID] int NOT NULL,
    [DispensedBy] int NOT NULL,
    [DispenseDate] datetime2(3) NOT NULL CONSTRAINT [DF_C2_DispenseDate] DEFAULT (sysutcdatetime()),
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF_C2_DispenseStatus] DEFAULT (N'Đã hoàn thành'),
    [Note] nvarchar(255) NULL,
    [HerbOutboundID] int NULL,
    CONSTRAINT [UQ_C2_DispenseRx] UNIQUE ([PrescriptionID]),
    CONSTRAINT [PK_C2_MedicineDispense] PRIMARY KEY ([DispenseID])
);

CREATE TABLE [dbo].[Notification] (
    [NotificationID] int IDENTITY(1, 1) NOT NULL,
    [UserID] int NOT NULL,
    [Title] nvarchar(200) NOT NULL,
    [Message] nvarchar(MAX) NOT NULL,
    [IsRead] bit NOT NULL CONSTRAINT [DF__Notificat__IsRea__4C6B5938] DEFAULT ((0)),
    [CreatedAt] datetime NOT NULL CONSTRAINT [DF__Notificat__Creat__4D5F7D71] DEFAULT (getdate()),
    CONSTRAINT [PK__Notifica__20CF2E3289FDD82C] PRIMARY KEY ([NotificationID])
);

CREATE TABLE [dbo].[Patient] (
    [PatientID] int IDENTITY(1, 1) NOT NULL,
    [FullName] nvarchar(150) NOT NULL,
    [Gender] nvarchar(10) NULL,
    [DateOfBirth] date NULL,
    [Phone] varchar(20) NULL,
    [Address] nvarchar(255) NULL,
    [IdentityCard] varchar(20) NULL,
    [CreatedAt] datetime NOT NULL CONSTRAINT [DF__Patient__Created__4E53A1AA] DEFAULT (getdate()),
    [PatientCode] AS ('BN'+CONVERT([varchar](20),[PatientID])) PERSISTED,
    [Email] varchar(100) NULL,
    [IdentityCardIssuedDate] date NULL,
    [IdentityCardIssuedPlace] nvarchar(255) NULL,
    [PhotoUrl] nvarchar(500) NULL,
    [Province] nvarchar(100) NULL,
    [Ward] nvarchar(100) NULL,
    [Occupation] nvarchar(150) NULL,
    [Workplace] nvarchar(255) NULL,
    [Nationality] nvarchar(100) NULL,
    [Ethnicity] nvarchar(100) NULL,
    [AllergyNote] nvarchar(MAX) NULL,
    CONSTRAINT [PK__Patient__970EC346C9DEEA03] PRIMARY KEY ([PatientID]),
    CONSTRAINT [CK__Patient__Gender__6225902D] CHECK ([Gender]=N'Khác' OR [Gender]=N'Nữ' OR [Gender]=N'Nam')
);

CREATE TABLE [dbo].[PatientContact] (
    [ContactID] int IDENTITY(1, 1) NOT NULL,
    [PatientID] int NOT NULL,
    [FullName] nvarchar(150) NOT NULL,
    [Relationship] nvarchar(50) NULL,
    [Phone] varchar(20) NULL,
    CONSTRAINT [PK__PatientC__5C6625BB97A3317C] PRIMARY KEY ([ContactID])
);

CREATE TABLE [dbo].[PODetail] (
    [PODetailID] int IDENTITY(1, 1) NOT NULL,
    [POID] int NOT NULL,
    [HerbID] int NOT NULL,
    [OrderQuantity] decimal(12, 2) NOT NULL,
    [UnitPrice] decimal(18, 2) NOT NULL,
    [LineTotal] AS ([OrderQuantity]*[UnitPrice]),
    CONSTRAINT [PK__PODetail__4EB47B5E99432C4B] PRIMARY KEY ([PODetailID])
);

CREATE TABLE [dbo].[PurchaseOrder] (
    [POID] int IDENTITY(1, 1) NOT NULL,
    [POCode] varchar(50) NOT NULL,
    [SupplierID] int NOT NULL,
    [CreatedBy] int NOT NULL,
    [RequestID] int NULL,
    [OrderDate] datetime NOT NULL CONSTRAINT [DF__PurchaseO__Order__4F47C5E3] DEFAULT (getdate()),
    [DeliveryDate] date NULL,
    [TotalAmount] decimal(18, 2) NOT NULL CONSTRAINT [DF__PurchaseO__Total__503BEA1C] DEFAULT ((0)),
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF__PurchaseO__Statu__51300E55] DEFAULT (N'Mới tạo'),
    [DriverName] nvarchar(100) NULL,
    [VehicleNumber] nvarchar(50) NULL,
    CONSTRAINT [UQ__Purchase__40ACF5B84C7D1975] UNIQUE ([POCode]),
    CONSTRAINT [PK__Purchase__5F02A2F42CC8F121] PRIMARY KEY ([POID])
);

CREATE TABLE [dbo].[ReceiptDetail] (
    [ReceiptDetailID] int IDENTITY(1, 1) NOT NULL,
    [ReceiptID] int NOT NULL,
    [BatchID] int NOT NULL,
    [Quantity] decimal(12, 2) NOT NULL,
    [UnitPrice] decimal(18, 2) NOT NULL,
    [LineTotal] AS ([Quantity]*[UnitPrice]),
    CONSTRAINT [PK__ReceiptD__82FADEDB4C87099F] PRIMARY KEY ([ReceiptDetailID])
);

CREATE TABLE [dbo].[ReceiptHistory] (
    [HistoryID] int IDENTITY(1, 1) NOT NULL,
    [BatchID] int NOT NULL,
    [ReceiptID] int NOT NULL,
    [QuantityChanged] decimal(12, 2) NOT NULL,
    [BalanceAfter] decimal(12, 2) NOT NULL,
    [ChangeDate] datetime NOT NULL CONSTRAINT [DF__ReceiptHi__Chang__5224328E] DEFAULT (getdate()),
    CONSTRAINT [PK__ReceiptH__4D7B4ADD09D345B3] PRIMARY KEY ([HistoryID])
);

CREATE TABLE [dbo].[Role] (
    [RoleID] int IDENTITY(1, 1) NOT NULL,
    [RoleCode] varchar(50) NOT NULL,
    [RoleName] nvarchar(100) NOT NULL,
    [Description] nvarchar(255) NULL,
    CONSTRAINT [UQ__Role__D62CB59C76180E79] UNIQUE ([RoleCode]),
    CONSTRAINT [PK__Role__8AFACE3A7CC8F9F1] PRIMARY KEY ([RoleID])
);

CREATE TABLE [dbo].[Service] (
    [ServiceID] int IDENTITY(1, 1) NOT NULL,
    [ServiceCode] varchar(50) NOT NULL,
    [ServiceName] nvarchar(150) NOT NULL,
    [Price] decimal(18, 2) NOT NULL CONSTRAINT [DF__Service__Price__531856C7] DEFAULT ((0)),
    [Unit] nvarchar(50) NOT NULL,
    [Description] nvarchar(255) NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF__Service__IsActiv__540C7B00] DEFAULT ((1)),
    CONSTRAINT [UQ__Service__A01D74C9211DAA9E] UNIQUE ([ServiceCode]),
    CONSTRAINT [PK__Service__C51BB0EA566A3427] PRIMARY KEY ([ServiceID])
);

CREATE TABLE [dbo].[Supplier] (
    [SupplierID] int IDENTITY(1, 1) NOT NULL,
    [SupplierCode] varchar(50) NOT NULL,
    [SupplierName] nvarchar(200) NOT NULL,
    [Phone] varchar(20) NULL,
    [Email] varchar(100) NULL,
    [Address] nvarchar(255) NULL,
    [TaxCode] varchar(50) NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF__Supplier__IsActi__55009F39] DEFAULT ((1)),
    CONSTRAINT [UQ__Supplier__44BE981BB74BD30A] UNIQUE ([SupplierCode]),
    CONSTRAINT [PK__Supplier__4BE66694836C2339] PRIMARY KEY ([SupplierID])
);

CREATE TABLE [dbo].[SupplierReturn] (
    [ReturnID] int IDENTITY(1, 1) NOT NULL,
    [ReturnCode] varchar(50) NOT NULL,
    [SupplierName] nvarchar(200) NOT NULL,
    [ReceiptID] int NULL,
    [ReceiptCode] varchar(50) NOT NULL,
    [BatchCode] varchar(50) NOT NULL,
    [WarehouseID] int NOT NULL CONSTRAINT [DF__SupplierR__Wareh__4830B400] DEFAULT ((1)),
    [CreatedBy] int NOT NULL CONSTRAINT [DF__SupplierR__Creat__4924D839] DEFAULT ((1)),
    [CreatedByName] nvarchar(150) NULL,
    [CreatedDate] datetime NOT NULL CONSTRAINT [DF__SupplierR__Creat__4A18FC72] DEFAULT (getdate()),
    [TotalReturnQuantity] decimal(18, 2) NOT NULL CONSTRAINT [DF__SupplierR__Total__4B0D20AB] DEFAULT ((0)),
    [TotalReturnValue] decimal(18, 2) NOT NULL CONSTRAINT [DF__SupplierR__Total__4C0144E4] DEFAULT ((0)),
    [ReasonCategory] nvarchar(100) NOT NULL,
    [ReasonNote] nvarchar(500) NULL,
    [Status] nvarchar(50) NOT NULL CONSTRAINT [DF__SupplierR__Statu__4CF5691D] DEFAULT (N'Đề nghị trả'),
    [ApprovedBy] int NULL,
    [ApprovedByName] nvarchar(150) NULL,
    [ApprovedDate] datetime NULL,
    [ApprovalNote] nvarchar(500) NULL,
    [HandedOverBy] int NULL,
    [HandedOverByName] nvarchar(150) NULL,
    [HandedOverDate] datetime NULL,
    [HandoverNote] nvarchar(500) NULL,
    [RejectionReason] nvarchar(500) NULL,
    [CreatedAt] datetime NOT NULL CONSTRAINT [DF__SupplierR__Creat__4DE98D56] DEFAULT (getdate()),
    [UpdatedAt] datetime NOT NULL CONSTRAINT [DF__SupplierR__Updat__4EDDB18F] DEFAULT (getdate()),
    [VehicleNumber] nvarchar(100) NULL,
    [ReceiverName] nvarchar(150) NULL,
    CONSTRAINT [UQ__Supplier__4CF726C90289F01A] UNIQUE ([ReturnCode]),
    CONSTRAINT [PK__Supplier__F445E988506A55D2] PRIMARY KEY ([ReturnID])
);

CREATE TABLE [dbo].[SupplierReturnDetail] (
    [ReturnDetailID] int IDENTITY(1, 1) NOT NULL,
    [ReturnID] int NOT NULL,
    [BatchID] int NULL,
    [HerbID] int NULL,
    [HerbCode] varchar(50) NULL,
    [HerbName] nvarchar(200) NOT NULL,
    [SupplierBatchCode] varchar(100) NULL,
    [ExpiryDate] date NULL,
    [AvailableQuantity] decimal(18, 2) NOT NULL CONSTRAINT [DF__SupplierR__Avail__51BA1E3A] DEFAULT ((0)),
    [ReturnQuantity] decimal(18, 2) NOT NULL,
    [UnitPrice] decimal(18, 2) NOT NULL CONSTRAINT [DF__SupplierR__UnitP__52AE4273] DEFAULT ((0)),
    [LineTotal] decimal(18, 2) NOT NULL CONSTRAINT [DF__SupplierR__LineT__53A266AC] DEFAULT ((0)),
    [Reason] nvarchar(500) NULL,
    [OriginalReceiptCode] varchar(50) NULL,
    CONSTRAINT [PK__Supplier__8B89C9EA67D18EA1] PRIMARY KEY ([ReturnDetailID])
);

CREATE TABLE [dbo].[TreatmentPlan] (
    [PlanID] int IDENTITY(1, 1) NOT NULL,
    [PlanCode] AS ('LT'+CONVERT([varchar](20),[PlanID])) PERSISTED,
    [RecordID] int NOT NULL,
    [DoctorID] int NOT NULL,
    [PlanName] nvarchar(200) NOT NULL,
    [TreatmentType] varchar(10) NOT NULL,
    [PlannedSessionCount] int NOT NULL,
    [Description] nvarchar(MAX) NULL,
    [Status] varchar(20) NOT NULL CONSTRAINT [DF_C2_PlanStatus] DEFAULT ('DRAFT'),
    [StartDate] date NULL,
    [EndDate] date NULL,
    [ConfirmedAt] datetime2(3) NULL,
    [CreatedAt] datetime2(3) NOT NULL CONSTRAINT [DF_C2_PlanAt] DEFAULT (sysutcdatetime()),
    [UpdatedAt] datetime2(3) NULL,
    [RowVersion] timestamp NOT NULL,
    [SessionDetailsJson] nvarchar(MAX) NULL,
    CONSTRAINT [PK_C2_TreatmentPlan] PRIMARY KEY ([PlanID]),
    CONSTRAINT [CK_C2_PlanConfirmed] CHECK (NOT ([Status]='COMPLETED' OR [Status]='IN_PROGRESS' OR [Status]='CONFIRMED') OR [ConfirmedAt] IS NOT NULL),
    CONSTRAINT [CK_C2_PlanCount] CHECK ([PlannedSessionCount]>(0) AND ([TreatmentType]<>'SINGLE' OR [PlannedSessionCount]=(1))),
    CONSTRAINT [CK_C2_PlanDates] CHECK ([EndDate] IS NULL OR [StartDate] IS NULL OR [EndDate]>=[StartDate]),
    CONSTRAINT [CK_C2_PlanStatus] CHECK ([Status]='CANCELLED' OR [Status]='COMPLETED' OR [Status]='IN_PROGRESS' OR [Status]='CONFIRMED' OR [Status]='DRAFT'),
    CONSTRAINT [CK_C2_PlanType] CHECK ([TreatmentType]='COURSE' OR [TreatmentType]='SINGLE')
);

CREATE TABLE [dbo].[TreatmentPlanDetail] (
    [PlanDetailID] int IDENTITY(1, 1) NOT NULL,
    [PlanID] int NOT NULL,
    [ServiceID] int NOT NULL,
    [ServiceNameSnapshot] nvarchar(150) NOT NULL,
    [UnitSnapshot] nvarchar(50) NOT NULL,
    [UnitPrice] decimal(18, 2) NOT NULL,
    [PlannedQuantity] int NOT NULL,
    [Instructions] nvarchar(MAX) NULL,
    CONSTRAINT [UQ_C2_PlanService] UNIQUE ([PlanID], [ServiceID]),
    CONSTRAINT [PK_C2_TreatmentPlanDetail] PRIMARY KEY ([PlanDetailID]),
    CONSTRAINT [CK_C2_PlanPrice] CHECK ([UnitPrice]>=(0)),
    CONSTRAINT [CK_C2_PlanQuantity] CHECK ([PlannedQuantity]>(0))
);

CREATE TABLE [dbo].[TreatmentSession] (
    [SessionID] int IDENTITY(1, 1) NOT NULL,
    [PlanID] int NOT NULL,
    [SessionNumber] int NOT NULL,
    [AssignedDoctorID] int NULL,
    [PerformedBy] int NULL,
    [RequestedBy] int NULL,
    [RequestedAt] datetime2(3) NULL,
    [ScheduledDate] date NULL,
    [StartedAt] datetime2(3) NULL,
    [CompletedAt] datetime2(3) NULL,
    [Status] varchar(20) NOT NULL CONSTRAINT [DF_C2_SessionStatus] DEFAULT ('PLANNED'),
    [ResultNote] nvarchar(MAX) NULL,
    [CreatedAt] datetime2(3) NOT NULL CONSTRAINT [DF_C2_SessionAt] DEFAULT (sysutcdatetime()),
    [RowVersion] timestamp NOT NULL,
    [Shift] varchar(10) NULL,
    [RequestCode] varchar(40) NULL,
    [QueueNumber] int NULL,
    CONSTRAINT [UQ_C2_SessionNumber] UNIQUE ([PlanID], [SessionNumber]),
    CONSTRAINT [PK_C2_TreatmentSession] PRIMARY KEY ([SessionID]),
    CONSTRAINT [CK_C2_SessionNumber] CHECK ([SessionNumber]>(0)),
    CONSTRAINT [CK_C2_SessionStatus] CHECK ([Status]='EXPIRED' OR [Status]='CANCELLED' OR [Status]='COMPLETED' OR [Status]='IN_PROGRESS' OR [Status]='REQUESTED' OR [Status]='PLANNED'),
    CONSTRAINT [CK_C2_SessionTimes] CHECK ((NOT ([Status]='COMPLETED' OR [Status]='IN_PROGRESS') OR [StartedAt] IS NOT NULL AND [PerformedBy] IS NOT NULL) AND ([Status]<>'COMPLETED' OR [CompletedAt] IS NOT NULL AND [CompletedAt]>=[StartedAt]) AND ([Status]<>'REQUESTED' OR [RequestedAt] IS NOT NULL AND [RequestedBy] IS NOT NULL)),
    CONSTRAINT [CK_TreatmentQueue] CHECK ([QueueNumber] IS NULL OR [QueueNumber]>(0) AND [ScheduledDate] IS NOT NULL AND [RequestCode] IS NOT NULL AND [Shift] IS NOT NULL),
    CONSTRAINT [CK_TreatmentShift] CHECK ([Shift] IS NULL OR ([Shift]='AFTERNOON' OR [Shift]='MORNING'))
);

CREATE TABLE [dbo].[UsageHistory] (
    [UsageID] int IDENTITY(1, 1) NOT NULL,
    [SessionID] int NOT NULL,
    [PlanDetailID] int NOT NULL,
    [PerformedBy] int NOT NULL,
    [Quantity] int NOT NULL CONSTRAINT [DF_C2_UsageQty] DEFAULT ((1)),
    [ExecutionTime] datetime2(3) NOT NULL CONSTRAINT [DF_C2_ExecutionTime] DEFAULT (sysutcdatetime()),
    [ResultNote] nvarchar(500) NULL,
    CONSTRAINT [UQ_C2_UsageService] UNIQUE ([SessionID], [PlanDetailID]),
    CONSTRAINT [PK_C2_UsageHistory] PRIMARY KEY ([UsageID]),
    CONSTRAINT [CK_C2_UsageQty] CHECK ([Quantity]>(0))
);

CREATE TABLE [dbo].[User] (
    [UserID] int IDENTITY(1, 1) NOT NULL,
    [Username] varchar(50) NOT NULL,
    [PasswordHash] varchar(255) NOT NULL,
    [FullName] nvarchar(150) NOT NULL,
    [Email] varchar(100) NULL,
    [Phone] varchar(20) NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF__User__IsActive__5BAD9CC8] DEFAULT ((1)),
    [CreatedAt] datetime NOT NULL CONSTRAINT [DF__User__CreatedAt__5CA1C101] DEFAULT (getdate()),
    CONSTRAINT [UQ__User__536C85E4A762A58F] UNIQUE ([Username]),
    CONSTRAINT [PK__User__1788CCACC664DDE8] PRIMARY KEY ([UserID])
);

CREATE TABLE [dbo].[UserRole] (
    [UserID] int NOT NULL,
    [RoleID] int NOT NULL,
    [AssignedAt] datetime NOT NULL CONSTRAINT [DF__UserRole__Assign__5D95E53A] DEFAULT (getdate()),
    CONSTRAINT [PK__UserRole__AF27604F24054A58] PRIMARY KEY ([UserID], [RoleID])
);

CREATE TABLE [dbo].[Warehouse] (
    [WarehouseID] int IDENTITY(1, 1) NOT NULL,
    [WarehouseCode] varchar(50) NOT NULL,
    [WarehouseName] nvarchar(150) NOT NULL,
    [Location] nvarchar(255) NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF__Warehouse__IsAct__5E8A0973] DEFAULT ((1)),
    CONSTRAINT [UQ__Warehous__1686A05645EC2882] UNIQUE ([WarehouseCode]),
    CONSTRAINT [PK__Warehous__2608AFD9BD80854F] PRIMARY KEY ([WarehouseID])
);

CREATE TABLE [dbo].[WarehouseStorageLocation] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [WarehouseId] int NOT NULL,
    [Code] nvarchar(100) NOT NULL,
    [IsActive] bit NOT NULL CONSTRAINT [DF__Warehouse__IsAct__5F7E2DAC] DEFAULT ((1)),
    [MaxCapacityGrams] decimal(18, 3) NOT NULL CONSTRAINT [DF_WarehouseStorageLocation_MaxCapacityGrams] DEFAULT ((100000.000)),
    [StorageType] varchar(20) NOT NULL CONSTRAINT [DF_WarehouseStorageLocation_StorageType] DEFAULT ('STANDARD'),
    CONSTRAINT [UQ_WarehouseStorageLocation] UNIQUE ([WarehouseId], [Code]),
    CONSTRAINT [UQ_WarehouseStorageLocationScope] UNIQUE ([Id], [WarehouseId]),
    CONSTRAINT [PK__Warehous__3214EC07E27060AD] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_WarehouseStorageLocationCode] CHECK (len(ltrim(rtrim([Code])))>(0))
);

-- =============================================================================
-- FOREIGN KEYS
-- =============================================================================

ALTER TABLE [dbo].[AuditDetail] ADD CONSTRAINT [FK_AuditDetail_Audit] FOREIGN KEY ([AuditID]) REFERENCES [dbo].[InventoryAudit] ([AuditID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[AuditDetail] ADD CONSTRAINT [FK_AuditDetail_Batch] FOREIGN KEY ([BatchID]) REFERENCES [dbo].[Batch] ([BatchID]);
ALTER TABLE [dbo].[Batch] ADD CONSTRAINT [FK_Batch_Herb] FOREIGN KEY ([HerbID]) REFERENCES [dbo].[Herb] ([HerbID]);
ALTER TABLE [dbo].[Batch] ADD CONSTRAINT [FK_Batch_Warehouse] FOREIGN KEY ([WarehouseID]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);
ALTER TABLE [dbo].[Batch] ADD CONSTRAINT [FK_BatchStorageLocation] FOREIGN KEY ([StorageLocationId], [WarehouseID]) REFERENCES [dbo].[WarehouseStorageLocation] ([Id], [WarehouseId]);
ALTER TABLE [dbo].[DispenseDetail] ADD CONSTRAINT [FK_C2_DispenseDetail_Batch] FOREIGN KEY ([BatchID]) REFERENCES [dbo].[Batch] ([BatchID]);
ALTER TABLE [dbo].[DispenseDetail] ADD CONSTRAINT [FK_C2_DispenseDetail_Header] FOREIGN KEY ([DispenseID]) REFERENCES [dbo].[MedicineDispense] ([DispenseID]);
ALTER TABLE [dbo].[DispenseDetail] ADD CONSTRAINT [FK_C2_DispenseDetail_Herb] FOREIGN KEY ([HerbID]) REFERENCES [dbo].[Herb] ([HerbID]);
ALTER TABLE [dbo].[DispenseDetail] ADD CONSTRAINT [FK_HL_DispenseDetail_Outbound] FOREIGN KEY ([HerbOutboundDetailID], [BatchID], [HerbID]) REFERENCES [dbo].[HerbOutboundDetail] ([HerbOutboundDetailID], [BatchID], [HerbID]);
ALTER TABLE [dbo].[Disposal] ADD CONSTRAINT [FK_Disposal_User] FOREIGN KEY ([CreatedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[Disposal] ADD CONSTRAINT [FK_Disposal_Warehouse] FOREIGN KEY ([WarehouseID]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);
ALTER TABLE [dbo].[DisposalDetail] ADD CONSTRAINT [FK_DisposalDetail_Batch] FOREIGN KEY ([BatchID]) REFERENCES [dbo].[Batch] ([BatchID]);
ALTER TABLE [dbo].[DisposalDetail] ADD CONSTRAINT [FK_DisposalDetail_Disposal] FOREIGN KEY ([DisposalID]) REFERENCES [dbo].[Disposal] ([DisposalID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[Doctor] ADD CONSTRAINT [FK_Doctor_User] FOREIGN KEY ([UserID]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[ExaminationRegistration] ADD CONSTRAINT [FK_C2_Reg_Contact] FOREIGN KEY ([ContactID]) REFERENCES [dbo].[PatientContact] ([ContactID]);
ALTER TABLE [dbo].[ExaminationRegistration] ADD CONSTRAINT [FK_C2_Reg_Doctor] FOREIGN KEY ([DoctorID]) REFERENCES [dbo].[Doctor] ([DoctorID]);
ALTER TABLE [dbo].[ExaminationRegistration] ADD CONSTRAINT [FK_C2_Reg_Patient] FOREIGN KEY ([PatientID]) REFERENCES [dbo].[Patient] ([PatientID]);
ALTER TABLE [dbo].[ExaminationRegistration] ADD CONSTRAINT [FK_C2_Reg_User] FOREIGN KEY ([RegisteredBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[GoodsReceipt] ADD CONSTRAINT [FK_GoodsReceipt_PO] FOREIGN KEY ([POID]) REFERENCES [dbo].[PurchaseOrder] ([POID]);
ALTER TABLE [dbo].[GoodsReceipt] ADD CONSTRAINT [FK_GoodsReceipt_User] FOREIGN KEY ([ReceivedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[GoodsReceipt] ADD CONSTRAINT [FK_GoodsReceipt_Warehouse] FOREIGN KEY ([WarehouseID]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);
ALTER TABLE [dbo].[HerbalFormula] ADD CONSTRAINT [FK_C2_Formula_Doctor] FOREIGN KEY ([ProposedByDoctorID]) REFERENCES [dbo].[Doctor] ([DoctorID]);
ALTER TABLE [dbo].[HerbalFormula] ADD CONSTRAINT [FK_C2_Formula_Reviewer] FOREIGN KEY ([ReviewedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbalFormulaDetail] ADD CONSTRAINT [FK_C2_FormulaDetail_Formula] FOREIGN KEY ([HerbalFormulaID]) REFERENCES [dbo].[HerbalFormula] ([HerbalFormulaID]);
ALTER TABLE [dbo].[HerbalFormulaDetail] ADD CONSTRAINT [FK_C2_FormulaDetail_Herb] FOREIGN KEY ([HerbID]) REFERENCES [dbo].[Herb] ([HerbID]);
ALTER TABLE [dbo].[HerbalPrescription] ADD CONSTRAINT [FK_C2_Rx_Formula] FOREIGN KEY ([SourceHerbalFormulaID]) REFERENCES [dbo].[HerbalFormula] ([HerbalFormulaID]);
ALTER TABLE [dbo].[HerbalPrescription] ADD CONSTRAINT [FK_C2_Rx_Record] FOREIGN KEY ([RecordID]) REFERENCES [dbo].[MedicalRecord] ([RecordID]);
ALTER TABLE [dbo].[HerbalPrescription] ADD CONSTRAINT [FK_C2_Rx_User] FOREIGN KEY ([CreatedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbalPrescriptionDetail] ADD CONSTRAINT [FK_C2_RxDetail_Herb] FOREIGN KEY ([HerbID]) REFERENCES [dbo].[Herb] ([HerbID]);
ALTER TABLE [dbo].[HerbalPrescriptionDetail] ADD CONSTRAINT [FK_C2_RxDetail_Rx] FOREIGN KEY ([PrescriptionID]) REFERENCES [dbo].[HerbalPrescription] ([PrescriptionID]);
ALTER TABLE [dbo].[HerbOutbound] ADD CONSTRAINT [FK_HL_HerbOutbound_IssuedBy] FOREIGN KEY ([IssuedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbOutbound] ADD CONSTRAINT [FK_HL_HerbOutbound_ReceivedBy] FOREIGN KEY ([ReceivedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbOutbound] ADD CONSTRAINT [FK_HL_OutboundReqV2] FOREIGN KEY ([HerbRequisitionID], [WarehouseID]) REFERENCES [dbo].[HerbRequisition] ([HerbRequisitionID], [WarehouseID]);
ALTER TABLE [dbo].[HerbOutboundDemand] ADD CONSTRAINT [FK__HerbOutbo__Outbo__7FEAFD3E] FOREIGN KEY ([OutboundDetailId]) REFERENCES [dbo].[HerbOutboundDetail] ([HerbOutboundDetailID]);
ALTER TABLE [dbo].[HerbOutboundDemand] ADD CONSTRAINT [FK__HerbOutbo__Requi__00DF2177] FOREIGN KEY ([RequisitionDetailId]) REFERENCES [dbo].[HerbRequisitionDetail] ([HerbRequisitionDetailID]);
ALTER TABLE [dbo].[HerbOutboundDetail] ADD CONSTRAINT [FK__HerbOutbo__Recei__01D345B0] FOREIGN KEY ([ReceivedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbOutboundDetail] ADD CONSTRAINT [FK_HL_HerbOutboundDetail_Batch] FOREIGN KEY ([BatchID], [HerbID], [WarehouseID]) REFERENCES [dbo].[Batch] ([BatchID], [HerbID], [WarehouseID]);
ALTER TABLE [dbo].[HerbOutboundDetail] ADD CONSTRAINT [FK_HL_OutboundHeaderV2] FOREIGN KEY ([HerbOutboundID], [HerbRequisitionID], [WarehouseID]) REFERENCES [dbo].[HerbOutbound] ([HerbOutboundID], [HerbRequisitionID], [WarehouseID]);
ALTER TABLE [dbo].[HerbOutboundDetail] ADD CONSTRAINT [FK_HL_OutboundRequestV2] FOREIGN KEY ([HerbRequisitionID]) REFERENCES [dbo].[HerbRequisition] ([HerbRequisitionID]);
ALTER TABLE [dbo].[HerbOutboundDetail] ADD CONSTRAINT [FK_OutboundStorageLocation] FOREIGN KEY ([StorageLocationId], [WarehouseID]) REFERENCES [dbo].[WarehouseStorageLocation] ([Id], [WarehouseId]);
ALTER TABLE [dbo].[HerbReceiptDiscrepancy] ADD CONSTRAINT [FK_HL_HerbReceiptDiscrepancy_Outbound] FOREIGN KEY ([HerbOutboundID]) REFERENCES [dbo].[HerbOutbound] ([HerbOutboundID]);
ALTER TABLE [dbo].[HerbReceiptDiscrepancy] ADD CONSTRAINT [FK_HL_HerbReceiptDiscrepancy_ReportedBy] FOREIGN KEY ([ReportedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbReceiptDiscrepancy] ADD CONSTRAINT [FK_HL_HerbReceiptDiscrepancy_ResolvedBy] FOREIGN KEY ([ResolvedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbReceiptDiscrepancyDetail] ADD CONSTRAINT [FK_HL_HerbReceiptDiscrepancyDetail_Expected] FOREIGN KEY ([HerbOutboundDetailID], [HerbOutboundID], [ExpectedQuantity]) REFERENCES [dbo].[HerbOutboundDetail] ([HerbOutboundDetailID], [HerbOutboundID], [IssuedQuantity]);
ALTER TABLE [dbo].[HerbReceiptDiscrepancyDetail] ADD CONSTRAINT [FK_HL_HerbReceiptDiscrepancyDetail_Report] FOREIGN KEY ([HerbReceiptDiscrepancyID], [HerbOutboundID]) REFERENCES [dbo].[HerbReceiptDiscrepancy] ([HerbReceiptDiscrepancyID], [HerbOutboundID]);
ALTER TABLE [dbo].[HerbRequisition] ADD CONSTRAINT [FK_HL_HerbRequisition_ClosedBy] FOREIGN KEY ([ClosedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbRequisition] ADD CONSTRAINT [FK_HL_HerbRequisition_RequestedBy] FOREIGN KEY ([RequestedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbRequisition] ADD CONSTRAINT [FK_HL_HerbRequisition_Rx] FOREIGN KEY ([PrescriptionID]) REFERENCES [dbo].[HerbalPrescription] ([PrescriptionID]);
ALTER TABLE [dbo].[HerbRequisition] ADD CONSTRAINT [FK_HL_HerbRequisition_Warehouse] FOREIGN KEY ([WarehouseID]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);
ALTER TABLE [dbo].[HerbRequisition] ADD CONSTRAINT [FK_RequisitionIssuedByV2] FOREIGN KEY ([IssuedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbRequisition] ADD CONSTRAINT [FK_RequisitionReceivedByV2] FOREIGN KEY ([ReceivedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbRequisitionDetail] ADD CONSTRAINT [FK_HL_HerbRequisitionDetail_RxLine] FOREIGN KEY ([PrescriptionDetailID], [PrescriptionID], [HerbID]) REFERENCES [dbo].[HerbalPrescriptionDetail] ([PrescriptionDetailID], [PrescriptionID], [HerbID]);
ALTER TABLE [dbo].[HerbRequisitionDetail] ADD CONSTRAINT [FK_HL_ReqLinePrescriptionV2] FOREIGN KEY ([HerbRequisitionID], [PrescriptionID]) REFERENCES [dbo].[HerbRequisitionPrescription] ([RequestId], [PrescriptionId]);
ALTER TABLE [dbo].[HerbRequisitionPrescription] ADD CONSTRAINT [FK__HerbRequi__Compl__12FDD1B2] FOREIGN KEY ([CompletedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[HerbRequisitionPrescription] ADD CONSTRAINT [FK__HerbRequi__Presc__13F1F5EB] FOREIGN KEY ([PrescriptionId]) REFERENCES [dbo].[HerbalPrescription] ([PrescriptionID]);
ALTER TABLE [dbo].[HerbRequisitionPrescription] ADD CONSTRAINT [FK__HerbRequi__Reque__14E61A24] FOREIGN KEY ([RequestId]) REFERENCES [dbo].[HerbRequisition] ([HerbRequisitionID]);
ALTER TABLE [dbo].[ImportRequest] ADD CONSTRAINT [FK_ImportRequest_User] FOREIGN KEY ([RequestedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[ImportRequestDetail] ADD CONSTRAINT [FK_ImportRequestDetail_Herb] FOREIGN KEY ([HerbID]) REFERENCES [dbo].[Herb] ([HerbID]);
ALTER TABLE [dbo].[ImportRequestDetail] ADD CONSTRAINT [FK_ImportRequestDetail_Request] FOREIGN KEY ([RequestID]) REFERENCES [dbo].[ImportRequest] ([RequestID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[InventoryAudit] ADD CONSTRAINT [FK_InventoryAudit_User] FOREIGN KEY ([AuditedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[InventoryAudit] ADD CONSTRAINT [FK_InventoryAudit_Warehouse] FOREIGN KEY ([WarehouseID]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);
ALTER TABLE [dbo].[Invoice] ADD CONSTRAINT [FK_C2_Invoice_Cashier] FOREIGN KEY ([CashierID]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[Invoice] ADD CONSTRAINT [FK_C2_Invoice_Record] FOREIGN KEY ([RecordID]) REFERENCES [dbo].[MedicalRecord] ([RecordID]);
ALTER TABLE [dbo].[InvoiceDetail] ADD CONSTRAINT [FK_C2_InvoiceDetail_Header] FOREIGN KEY ([InvoiceID]) REFERENCES [dbo].[Invoice] ([InvoiceID]);
ALTER TABLE [dbo].[InvoiceDetail] ADD CONSTRAINT [FK_C2_InvoiceDetail_Plan] FOREIGN KEY ([PlanDetailID]) REFERENCES [dbo].[TreatmentPlanDetail] ([PlanDetailID]);
ALTER TABLE [dbo].[InvoiceDetail] ADD CONSTRAINT [FK_C2_InvoiceDetail_Rx] FOREIGN KEY ([PrescriptionID]) REFERENCES [dbo].[HerbalPrescription] ([PrescriptionID]);
ALTER TABLE [dbo].[MedicalRecord] ADD CONSTRAINT [FK_C2_Record_Doctor] FOREIGN KEY ([DoctorID]) REFERENCES [dbo].[Doctor] ([DoctorID]);
ALTER TABLE [dbo].[MedicalRecord] ADD CONSTRAINT [FK_C2_Record_Patient] FOREIGN KEY ([PatientID]) REFERENCES [dbo].[Patient] ([PatientID]);
ALTER TABLE [dbo].[MedicalRecord] ADD CONSTRAINT [FK_C2_Record_Reg] FOREIGN KEY ([RegistrationID]) REFERENCES [dbo].[ExaminationRegistration] ([RegistrationID]);
ALTER TABLE [dbo].[MedicineDispense] ADD CONSTRAINT [FK_C2_Dispense_Rx] FOREIGN KEY ([PrescriptionID]) REFERENCES [dbo].[HerbalPrescription] ([PrescriptionID]);
ALTER TABLE [dbo].[MedicineDispense] ADD CONSTRAINT [FK_C2_Dispense_User] FOREIGN KEY ([DispensedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[MedicineDispense] ADD CONSTRAINT [FK_C2_Dispense_Warehouse] FOREIGN KEY ([WarehouseID]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);
ALTER TABLE [dbo].[MedicineDispense] ADD CONSTRAINT [FK_HL_DispenseOutboundV2] FOREIGN KEY ([HerbOutboundID]) REFERENCES [dbo].[HerbOutbound] ([HerbOutboundID]);
ALTER TABLE [dbo].[Notification] ADD CONSTRAINT [FK_Notification_User] FOREIGN KEY ([UserID]) REFERENCES [dbo].[User] ([UserID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[PatientContact] ADD CONSTRAINT [FK_PatientContact_Patient] FOREIGN KEY ([PatientID]) REFERENCES [dbo].[Patient] ([PatientID]);
ALTER TABLE [dbo].[PODetail] ADD CONSTRAINT [FK_PODetail_Herb] FOREIGN KEY ([HerbID]) REFERENCES [dbo].[Herb] ([HerbID]);
ALTER TABLE [dbo].[PODetail] ADD CONSTRAINT [FK_PODetail_PO] FOREIGN KEY ([POID]) REFERENCES [dbo].[PurchaseOrder] ([POID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[PurchaseOrder] ADD CONSTRAINT [FK_PurchaseOrder_Creator] FOREIGN KEY ([CreatedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[PurchaseOrder] ADD CONSTRAINT [FK_PurchaseOrder_Request] FOREIGN KEY ([RequestID]) REFERENCES [dbo].[ImportRequest] ([RequestID]);
ALTER TABLE [dbo].[PurchaseOrder] ADD CONSTRAINT [FK_PurchaseOrder_Supplier] FOREIGN KEY ([SupplierID]) REFERENCES [dbo].[Supplier] ([SupplierID]);
ALTER TABLE [dbo].[ReceiptDetail] ADD CONSTRAINT [FK_ReceiptDetail_Batch] FOREIGN KEY ([BatchID]) REFERENCES [dbo].[Batch] ([BatchID]);
ALTER TABLE [dbo].[ReceiptDetail] ADD CONSTRAINT [FK_ReceiptDetail_Receipt] FOREIGN KEY ([ReceiptID]) REFERENCES [dbo].[GoodsReceipt] ([ReceiptID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[ReceiptHistory] ADD CONSTRAINT [FK_ReceiptHistory_Batch] FOREIGN KEY ([BatchID]) REFERENCES [dbo].[Batch] ([BatchID]);
ALTER TABLE [dbo].[ReceiptHistory] ADD CONSTRAINT [FK_ReceiptHistory_Receipt] FOREIGN KEY ([ReceiptID]) REFERENCES [dbo].[GoodsReceipt] ([ReceiptID]);
ALTER TABLE [dbo].[SupplierReturn] ADD CONSTRAINT [FK_SupplierReturn_ApprovedBy] FOREIGN KEY ([ApprovedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[SupplierReturn] ADD CONSTRAINT [FK_SupplierReturn_CreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[SupplierReturn] ADD CONSTRAINT [FK_SupplierReturn_HandedOverBy] FOREIGN KEY ([HandedOverBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[SupplierReturn] ADD CONSTRAINT [FK_SupplierReturn_Receipt] FOREIGN KEY ([ReceiptID]) REFERENCES [dbo].[GoodsReceipt] ([ReceiptID]);
ALTER TABLE [dbo].[SupplierReturn] ADD CONSTRAINT [FK_SupplierReturn_Warehouse] FOREIGN KEY ([WarehouseID]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);
ALTER TABLE [dbo].[SupplierReturnDetail] ADD CONSTRAINT [FK_SupplierReturnDetail_Batch] FOREIGN KEY ([BatchID]) REFERENCES [dbo].[Batch] ([BatchID]);
ALTER TABLE [dbo].[SupplierReturnDetail] ADD CONSTRAINT [FK_SupplierReturnDetail_Herb] FOREIGN KEY ([HerbID]) REFERENCES [dbo].[Herb] ([HerbID]);
ALTER TABLE [dbo].[SupplierReturnDetail] ADD CONSTRAINT [FK_SupplierReturnDetail_Return] FOREIGN KEY ([ReturnID]) REFERENCES [dbo].[SupplierReturn] ([ReturnID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[TreatmentPlan] ADD CONSTRAINT [FK_C2_Plan_Doctor] FOREIGN KEY ([DoctorID]) REFERENCES [dbo].[Doctor] ([DoctorID]);
ALTER TABLE [dbo].[TreatmentPlan] ADD CONSTRAINT [FK_C2_Plan_Record] FOREIGN KEY ([RecordID]) REFERENCES [dbo].[MedicalRecord] ([RecordID]);
ALTER TABLE [dbo].[TreatmentPlanDetail] ADD CONSTRAINT [FK_C2_PlanDetail_Plan] FOREIGN KEY ([PlanID]) REFERENCES [dbo].[TreatmentPlan] ([PlanID]);
ALTER TABLE [dbo].[TreatmentPlanDetail] ADD CONSTRAINT [FK_C2_PlanDetail_Service] FOREIGN KEY ([ServiceID]) REFERENCES [dbo].[Service] ([ServiceID]);
ALTER TABLE [dbo].[TreatmentSession] ADD CONSTRAINT [FK_C2_Session_Assigned] FOREIGN KEY ([AssignedDoctorID]) REFERENCES [dbo].[Doctor] ([DoctorID]);
ALTER TABLE [dbo].[TreatmentSession] ADD CONSTRAINT [FK_C2_Session_Performer] FOREIGN KEY ([PerformedBy]) REFERENCES [dbo].[Doctor] ([DoctorID]);
ALTER TABLE [dbo].[TreatmentSession] ADD CONSTRAINT [FK_C2_Session_Plan] FOREIGN KEY ([PlanID]) REFERENCES [dbo].[TreatmentPlan] ([PlanID]);
ALTER TABLE [dbo].[TreatmentSession] ADD CONSTRAINT [FK_C2_Session_User] FOREIGN KEY ([RequestedBy]) REFERENCES [dbo].[User] ([UserID]);
ALTER TABLE [dbo].[UsageHistory] ADD CONSTRAINT [FK_C2_Usage_Doctor] FOREIGN KEY ([PerformedBy]) REFERENCES [dbo].[Doctor] ([DoctorID]);
ALTER TABLE [dbo].[UsageHistory] ADD CONSTRAINT [FK_C2_Usage_PlanDetail] FOREIGN KEY ([PlanDetailID]) REFERENCES [dbo].[TreatmentPlanDetail] ([PlanDetailID]);
ALTER TABLE [dbo].[UsageHistory] ADD CONSTRAINT [FK_C2_Usage_Session] FOREIGN KEY ([SessionID]) REFERENCES [dbo].[TreatmentSession] ([SessionID]);
ALTER TABLE [dbo].[UserRole] ADD CONSTRAINT [FK_UserRole_Role] FOREIGN KEY ([RoleID]) REFERENCES [dbo].[Role] ([RoleID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[UserRole] ADD CONSTRAINT [FK_UserRole_User] FOREIGN KEY ([UserID]) REFERENCES [dbo].[User] ([UserID]) ON DELETE CASCADE;
ALTER TABLE [dbo].[WarehouseStorageLocation] ADD CONSTRAINT [FK__Warehouse__Wareh__3CF40B7E] FOREIGN KEY ([WarehouseId]) REFERENCES [dbo].[Warehouse] ([WarehouseID]);

-- =============================================================================
-- INDEXES
-- =============================================================================

CREATE INDEX [IX_Batch_Herb_ExpiryDate] ON [dbo].[Batch] ([HerbID], [ExpiryDate]);
CREATE UNIQUE INDEX [UX_HL_BatchScope] ON [dbo].[Batch] ([BatchID], [HerbID], [WarehouseID]);
CREATE INDEX [IX_HL_DispenseOutboundDetail] ON [dbo].[DispenseDetail] ([HerbOutboundDetailID]);
CREATE INDEX [IX_C2_RegDoctor] ON [dbo].[ExaminationRegistration] ([DoctorID], [BusinessDate], [Status], [IsPriority], [QueueNumber]);
CREATE INDEX [IX_C2_RegPatient] ON [dbo].[ExaminationRegistration] ([PatientID], [RegisteredAt]);
CREATE INDEX [IX_RegSessionWorkload] ON [dbo].[ExaminationRegistration] ([BusinessDate], [Session], [DoctorID], [Status]);
CREATE UNIQUE INDEX [UX_C2_RegCode] ON [dbo].[ExaminationRegistration] ([RegistrationCode]);
CREATE INDEX [IX_C2_FormulaStatus] ON [dbo].[HerbalFormula] ([Status], [IsActive], [FormulaName]);
CREATE UNIQUE INDEX [UX_C2_FormulaCode] ON [dbo].[HerbalFormula] ([FormulaCode]);
CREATE INDEX [IX_C2_RxRecord] ON [dbo].[HerbalPrescription] ([RecordID], [Status]);
CREATE UNIQUE INDEX [UX_C2_RxCode] ON [dbo].[HerbalPrescription] ([PrescriptionCode]);
CREATE UNIQUE INDEX [UX_HL_RxDetailScope] ON [dbo].[HerbalPrescriptionDetail] ([PrescriptionDetailID], [PrescriptionID], [HerbID]);
CREATE INDEX [IX_HL_OutboundQueue] ON [dbo].[HerbOutbound] ([WarehouseID], [IssuedAt]);
CREATE UNIQUE INDEX [UX_HL_OneOutbound] ON [dbo].[HerbOutbound] ([HerbRequisitionID]);
CREATE UNIQUE INDEX [UX_HL_OutboundCode] ON [dbo].[HerbOutbound] ([OutboundCode]);
CREATE UNIQUE INDEX [UX_HL_OutboundRxWarehouse] ON [dbo].[HerbOutbound] ([HerbOutboundID], [PrescriptionID], [WarehouseID]);
CREATE UNIQUE INDEX [UX_HL_OutboundScope] ON [dbo].[HerbOutbound] ([HerbOutboundID], [HerbRequisitionID], [PrescriptionID], [WarehouseID]);
CREATE UNIQUE INDEX [UX_HL_OutboundScopeV2] ON [dbo].[HerbOutbound] ([HerbOutboundID], [HerbRequisitionID], [WarehouseID]);
CREATE INDEX [IX_HL_Batch] ON [dbo].[HerbOutboundDetail] ([BatchID]);
CREATE UNIQUE INDEX [UX_HL_OutboundBatchHerb] ON [dbo].[HerbOutboundDetail] ([HerbOutboundDetailID], [BatchID], [HerbID]);
CREATE UNIQUE INDEX [UX_HL_OutboundExpected] ON [dbo].[HerbOutboundDetail] ([HerbOutboundDetailID], [HerbOutboundID], [IssuedQuantity]);
CREATE UNIQUE INDEX [UX_HL_OutboundLineBatch] ON [dbo].[HerbOutboundDetail] ([HerbOutboundID], [HerbRequisitionDetailID], [BatchID]);
CREATE INDEX [IX_HL_Reporter] ON [dbo].[HerbReceiptDiscrepancy] ([ReportedBy], [ReportedAt]);
CREATE INDEX [IX_HL_ReportQueue] ON [dbo].[HerbReceiptDiscrepancy] ([Status], [ReportedAt]);
CREATE UNIQUE INDEX [UX_HL_OneReport] ON [dbo].[HerbReceiptDiscrepancy] ([HerbOutboundID]);
CREATE UNIQUE INDEX [UX_HL_ReportCode] ON [dbo].[HerbReceiptDiscrepancy] ([ReportCode]);
CREATE UNIQUE INDEX [UX_HL_ReportOutbound] ON [dbo].[HerbReceiptDiscrepancy] ([HerbReceiptDiscrepancyID], [HerbOutboundID]);
CREATE INDEX [IX_HL_OutboundDetail] ON [dbo].[HerbReceiptDiscrepancyDetail] ([HerbOutboundDetailID]);
CREATE UNIQUE INDEX [UX_HL_ReportLine] ON [dbo].[HerbReceiptDiscrepancyDetail] ([HerbReceiptDiscrepancyID], [HerbOutboundDetailID]);
CREATE INDEX [IX_HL_ReqQueue] ON [dbo].[HerbRequisition] ([WarehouseID], [Status], [RequestedAt]);
CREATE UNIQUE INDEX [UX_HL_ReqRx] ON [dbo].[HerbRequisition] ([HerbRequisitionID], [PrescriptionID]);
CREATE UNIQUE INDEX [UX_HL_ReqScope] ON [dbo].[HerbRequisition] ([HerbRequisitionID], [PrescriptionID], [WarehouseID]);
CREATE UNIQUE INDEX [UX_HL_RequisitionCode] ON [dbo].[HerbRequisition] ([RequisitionCode]);
CREATE UNIQUE INDEX [UX_HL_ReqWarehouseV2] ON [dbo].[HerbRequisition] ([HerbRequisitionID], [WarehouseID]);
CREATE INDEX [IX_HL_RxDetail] ON [dbo].[HerbRequisitionDetail] ([PrescriptionDetailID]);
CREATE UNIQUE INDEX [UX_HL_ReqDetailScope] ON [dbo].[HerbRequisitionDetail] ([HerbRequisitionDetailID], [HerbRequisitionID], [PrescriptionID], [HerbID]);
CREATE UNIQUE INDEX [UX_HL_ReqRxDetail] ON [dbo].[HerbRequisitionDetail] ([HerbRequisitionID], [PrescriptionDetailID]);
CREATE UNIQUE INDEX [UX_HerbRequisitionPrescription_Active] ON [dbo].[HerbRequisitionPrescription] ([PrescriptionId]) WHERE ([IsActive]=(1));
CREATE INDEX [IX_C2_InvoiceRecord] ON [dbo].[Invoice] ([RecordID]);
CREATE UNIQUE INDEX [UX_C2_InvoiceCode] ON [dbo].[Invoice] ([InvoiceCode]);
CREATE UNIQUE INDEX [IX_InvoiceDetail_SourceKey] ON [dbo].[InvoiceDetail] ([SourceKey]) WHERE ([IsActive]=(1) AND [SourceKey] IS NOT NULL);
CREATE INDEX [IX_C2_RecordDoctor] ON [dbo].[MedicalRecord] ([DoctorID], [Status], [ExamDate]);
CREATE INDEX [IX_C2_RecordPatient] ON [dbo].[MedicalRecord] ([PatientID], [ExamDate]);
CREATE INDEX [IX_HL_DispenseOutbound] ON [dbo].[MedicineDispense] ([HerbOutboundID]);
CREATE UNIQUE INDEX [UX_C2_DispenseCode] ON [dbo].[MedicineDispense] ([DispenseCode]);
CREATE INDEX [IX_PatientContact_PatientID] ON [dbo].[PatientContact] ([PatientID]);
CREATE INDEX [IX_C2_PlanRecord] ON [dbo].[TreatmentPlan] ([RecordID], [Status]);
CREATE UNIQUE INDEX [UX_C2_PlanCode] ON [dbo].[TreatmentPlan] ([PlanCode]);
CREATE INDEX [IX_C2_SessionDoctor] ON [dbo].[TreatmentSession] ([AssignedDoctorID], [Status], [ScheduledDate]);
CREATE INDEX [IX_TreatmentWorkload] ON [dbo].[TreatmentSession] ([ScheduledDate], [Shift], [AssignedDoctorID], [Status]);
CREATE UNIQUE INDEX [UX_TreatmentQueue] ON [dbo].[TreatmentSession] ([ScheduledDate], [QueueNumber]) WHERE ([QueueNumber] IS NOT NULL);
CREATE UNIQUE INDEX [UX_TreatmentRequestCode] ON [dbo].[TreatmentSession] ([RequestCode]) WHERE ([RequestCode] IS NOT NULL);
