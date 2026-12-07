CREATE TABLE IF NOT EXISTS Role (
    Id INTEGER PRIMARY KEY,
    Code TEXT NOT NULL UNIQUE,
    Name TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS UserAccount (
    Id INTEGER PRIMARY KEY,
    Login TEXT NOT NULL UNIQUE,
    DisplayName TEXT NOT NULL,
    PasswordHash TEXT NOT NULL,
    IsActive INTEGER NOT NULL DEFAULT 1 CHECK (IsActive IN (0, 1)),
    RoleId INTEGER NOT NULL REFERENCES Role(Id)
);
CREATE TABLE IF NOT EXISTS EquipmentType (
    Id INTEGER PRIMARY KEY,
    Name TEXT NOT NULL UNIQUE
);
CREATE TABLE IF NOT EXISTS EquipmentModel (
    Id INTEGER PRIMARY KEY,
    TypeId INTEGER NOT NULL REFERENCES EquipmentType(Id),
    Manufacturer TEXT NOT NULL,
    Name TEXT NOT NULL,
    UNIQUE (TypeId, Manufacturer, Name)
);
CREATE TABLE IF NOT EXISTS Location (
    Id INTEGER PRIMARY KEY,
    Code TEXT NOT NULL UNIQUE,
    Name TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS AssetStatus (
    Id INTEGER PRIMARY KEY,
    Code TEXT NOT NULL UNIQUE,
    Name TEXT NOT NULL UNIQUE
);
CREATE TABLE IF NOT EXISTS Equipment (
    Id INTEGER PRIMARY KEY,
    InventoryNumber TEXT NOT NULL UNIQUE,
    ModelId INTEGER NOT NULL REFERENCES EquipmentModel(Id),
    LocationId INTEGER NOT NULL REFERENCES Location(Id),
    StatusId INTEGER NOT NULL REFERENCES AssetStatus(Id),
    SerialNumber TEXT,
    CommissionedOn TEXT,
    UpdatedAt TEXT NOT NULL,
    Version INTEGER NOT NULL DEFAULT 1 CHECK (Version >= 1),
    CHECK (length(InventoryNumber) BETWEEN 1 AND 32
        AND substr(InventoryNumber, 1, 1) GLOB '[A-Z0-9]'
        AND InventoryNumber NOT GLOB '*[^A-Z0-9-]*')
);
CREATE TABLE IF NOT EXISTS ComponentType (
    Id INTEGER PRIMARY KEY,
    Name TEXT NOT NULL UNIQUE
);
CREATE TABLE IF NOT EXISTS ComponentModel (
    Id INTEGER PRIMARY KEY,
    TypeId INTEGER NOT NULL REFERENCES ComponentType(Id),
    Manufacturer TEXT NOT NULL,
    Name TEXT NOT NULL,
    UNIQUE (TypeId, Manufacturer, Name)
);
CREATE TABLE IF NOT EXISTS Component (
    Id INTEGER PRIMARY KEY,
    ModelId INTEGER NOT NULL REFERENCES ComponentModel(Id),
    SerialNumber TEXT
);
CREATE TABLE IF NOT EXISTS ComponentInstallation (
    Id INTEGER PRIMARY KEY,
    EquipmentId INTEGER NOT NULL REFERENCES Equipment(Id),
    ComponentId INTEGER NOT NULL REFERENCES Component(Id),
    SlotCode TEXT NOT NULL,
    InstalledAt TEXT NOT NULL,
    RemovedAt TEXT,
    CHECK (length(SlotCode) BETWEEN 1 AND 15),
    CHECK (RemovedAt IS NULL OR RemovedAt >= InstalledAt)
);
CREATE TABLE IF NOT EXISTS EquipmentEvent (
    Id INTEGER PRIMARY KEY,
    EquipmentId INTEGER NOT NULL REFERENCES Equipment(Id),
    AuthorId INTEGER NOT NULL REFERENCES UserAccount(Id),
    Kind TEXT NOT NULL CHECK (Kind IN ('created','updated','installed','removed','replaced','maintenance')),
    RegisteredAt TEXT NOT NULL,
    Description TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS UX_Installation_ActiveComponent
    ON ComponentInstallation (ComponentId) WHERE RemovedAt IS NULL;
CREATE UNIQUE INDEX IF NOT EXISTS UX_Installation_ActiveSlot
    ON ComponentInstallation (EquipmentId, SlotCode) WHERE RemovedAt IS NULL;
CREATE INDEX IF NOT EXISTS IX_Event_Equipment_Time
    ON EquipmentEvent (EquipmentId, RegisteredAt DESC, Id DESC);
CREATE INDEX IF NOT EXISTS IX_Installation_Equipment_Time
    ON ComponentInstallation (EquipmentId, InstalledAt, RemovedAt);
CREATE INDEX IF NOT EXISTS IX_Equipment_Location_Status
    ON Equipment (LocationId, StatusId, InventoryNumber);
