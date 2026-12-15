-- A made-up CNMM 2.4 database for tests (demo-stack/dev/README.md): six invented tables, in Danish and English. Release 2
-- has other numbers and one table more. Nothing in it is real.
-- Sample CNMM 2.4 database, release 2. THE NUMBERS ARE FAKE.
begin;
set client_encoding = 'UTF8';
create schema cnmm;
set local search_path = cnmm;

-- The CNMM 2.4 tables for PostgreSQL, from PxTools/PCAxis.Sql (Apache License 2.0): the main language's from
-- its model (a_codegenerator2/Comments_in_model), another language's from SqlDbConfig_24.cs.
-- scripts/generate_sample_cnmm.py runs the part after the marker once for each other language.

create table Attribute (
  MainTable varchar(20) not null,
  Attribute varchar(20) not null,
  AttributeColumn varchar(41) not null,
  PresText varchar(25),
  SequenceNo integer not null,
  Description varchar(200),
  ValueSet varchar(30),
  ColumnLength integer not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Attribute)
);

create table ColumnCode (
  MetaTable varchar(30) not null,
  ColumnName varchar(30) not null,
  Code varchar(10) not null,
  PresText varchar(80) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MetaTable, ColumnName, Code)
);

create table Contents (
  MainTable varchar(20) not null,
  Contents varchar(20) not null,
  PresText varchar(250) not null,
  PresTextS varchar(80),
  PresCode varchar(8) not null,
  Copyright varchar(1) not null,
  StatAuthority varchar(20) not null,
  Producer varchar(20) not null,
  LastUpdated timestamp,
  Published timestamp,
  Unit varchar(60) not null,
  PresDecimals integer not null,
  PresCellsZero varchar(1) not null,
  PresMissingLine varchar(2),
  AggregPossible varchar(1) not null,
  RefPeriod varchar(80),
  StockFA varchar(1) not null,
  BasePeriod varchar(20),
  CFPrices varchar(1),
  DayAdj varchar(1) not null,
  SeasAdj varchar(1) not null,
  FootnoteContents varchar(1) not null,
  FootnoteVariable varchar(1) not null,
  FootnoteValue varchar(1) not null,
  FootnoteTime varchar(1) not null,
  StoreColumnNo integer not null,
  StoreFormat varchar(1) not null,
  StoreNoChar integer not null,
  StoreDecimals integer not null,
  MetaId varchar(100),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Contents)
);

create table ContentsTime (
  MainTable varchar(20) not null,
  Contents varchar(20) not null,
  TimePeriod varchar(20) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Contents, TimePeriod)
);

create table DataStorage (
  ProductCode varchar(20) not null,
  ServerName varchar(8) not null,
  DatabaseName varchar(30) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (ProductCode)
);

create table Footnote (
  FootnoteNo numeric not null,
  FootnoteType varchar(1) not null,
  ShowFootnote varchar(1) not null,
  MandOpt varchar(1) not null,
  FootnoteText text not null,
  PresCharacter varchar(20),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (FootnoteNo)
);

create table FootnoteContTime (
  MainTable varchar(20) not null,
  Contents varchar(20) not null,
  TimePeriod varchar(20) not null,
  FootnoteNo numeric not null,
  Cellnote varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Contents, TimePeriod, FootnoteNo)
);

create table FootnoteContValue (
  MainTable varchar(20) not null,
  Contents varchar(20) not null,
  Variable varchar(20) not null,
  ValuePool varchar(20) not null,
  ValueCode varchar(400) not null,
  FootnoteNo numeric not null,
  Cellnote varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Contents, Variable, ValuePool, ValueCode, FootnoteNo)
);

create table FootnoteContVbl (
  MainTable varchar(20) not null,
  Contents varchar(20) not null,
  Variable varchar(20) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Contents, Variable, FootnoteNo)
);

create table FootnoteContents (
  MainTable varchar(20) not null,
  Contents varchar(20) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Contents, FootnoteNo)
);

create table FootnoteGrouping (
  Grouping varchar(30) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null
);

create table FootnoteMainTable (
  MainTable varchar(20) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, FootnoteNo)
);

create table FootnoteMaintTime (
  MainTable varchar(20) not null,
  TimePeriod varchar(20) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, TimePeriod, FootnoteNo)
);

create table FootnoteMaintValue (
  MainTable varchar(20) not null,
  Variable varchar(20) not null,
  ValuePool varchar(20) not null,
  ValueCode varchar(400) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Variable, ValuePool, ValueCode, FootnoteNo)
);

create table FootnoteMenuSel (
  Menu varchar(80) not null,
  Selection varchar(80) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Menu, Selection, FootnoteNo)
);

create table FootnoteSubTable (
  MainTable varchar(20) not null,
  SubTable varchar(20) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, SubTable, FootnoteNo)
);

create table FootnoteValue (
  ValuePool varchar(20) not null,
  ValueCode varchar(400) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (ValuePool, ValueCode, FootnoteNo)
);

create table FootnoteValueSetValue (
  ValuePool varchar(20) not null,
  ValueSet varchar(30) not null,
  ValueCode varchar(20) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (ValuePool, ValueSet, ValueCode, FootnoteNo)
);

create table FootnoteVariable (
  Variable varchar(20) not null,
  FootnoteNo numeric not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Variable, FootnoteNo)
);

create table Grouping (
  Grouping varchar(30) not null,
  ValuePool varchar(20) not null,
  PresText varchar(100) not null,
  Hierarchy varchar(1) not null,
  GroupPres varchar(1) not null,
  Description varchar(200),
  MetaId varchar(100),
  SortCode varchar(20),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  DefaultInGui varchar(1),
  primary key (Grouping)
);

create table GroupingLevel (
  Grouping varchar(30) not null,
  LevelNo numeric not null,
  LevelText varchar(250),
  GeoAreaNo numeric,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Grouping, LevelNo)
);

create table Link (
  LinkId integer not null,
  Link varchar(250) not null,
  LinkType varchar(10),
  LinkFormat varchar(1),
  LinkText varchar(250) not null,
  PresCategory varchar(1) not null,
  LinkPres varchar(1),
  SortCode varchar(20),
  Description varchar(200),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (LinkId)
);

create table LinkMenuSelection (
  Menu varchar(80) not null,
  Selection varchar(80) not null,
  LinkId integer not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Menu, Selection, LinkId)
);

create table MainTable (
  MainTable varchar(20) not null,
  TableStatus varchar(1) not null,
  PresText varchar(1000) not null,
  PresTextS varchar(1000),
  ContentsVariable varchar(80),
  TableId varchar(20) not null,
  PresCategory varchar(1) not null,
  FirstPublished timestamp,
  SpecCharExists varchar(1) not null,
  SubjectCode varchar(20) not null,
  MetaId varchar(100),
  ProductCode varchar(20) not null,
  TimeScale varchar(20) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable)
);

create table MainTablePerson (
  MainTable varchar(20) not null,
  PersonCode varchar(20) not null,
  RolePerson varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, PersonCode, RolePerson)
);

create table MainTableVariableHierarchy (
  MainTable varchar(20) not null,
  Variable varchar(20) not null,
  Grouping varchar(30) not null,
  ShowLevels numeric,
  AllLevelsStored varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Variable, Grouping)
);

create table MenuSelection (
  Menu varchar(80) not null,
  Selection varchar(80) not null,
  PresText varchar(100),
  PresTextS varchar(20),
  Description varchar(200),
  LevelNo varchar(1) not null,
  SortCode varchar(20),
  Presentation varchar(1) not null,
  MetaId varchar(100),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Menu, Selection)
);

create table MetaAdm (
  Property varchar(30) not null,
  Value varchar(20) not null,
  Description varchar(200),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Property)
);

create table MetabaseInfo (
  Model varchar(20) not null,
  ModelVersion varchar(10) not null,
  DatabaseRole varchar(20) not null,
  primary key (Model)
);

create table Organization (
  OrganizationCode varchar(20) not null,
  OrganizationName varchar(60) not null,
  Department varchar(60),
  Unit varchar(60),
  WebAddress varchar(100),
  MetaId varchar(100),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (OrganizationCode)
);

create table Person (
  PersonCode varchar(20) not null,
  OrganizationCode varchar(20) not null,
  Forename varchar(50),
  Surname varchar(50) not null,
  PhonePrefix varchar(4) not null,
  PhoneNo varchar(20) not null,
  FaxNo varchar(20),
  Email varchar(80),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (PersonCode)
);

create table SecondaryLanguage (
  MainTable varchar(20) not null,
  Language varchar(20) not null,
  CompletelyTranslated varchar(1),
  Published varchar(1),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, Language)
);

create table SpecialCharacter (
  CharacterType varchar(2) not null,
  PresCharacter varchar(20) not null,
  AggregPossible varchar(1) not null,
  DataCellPres varchar(1) not null,
  DataCellFilled varchar(1),
  PresText varchar(200),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (CharacterType)
);

create table SubTable (
  MainTable varchar(20) not null,
  SubTable varchar(20) not null,
  PresText varchar(250) not null,
  CleanTable varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, SubTable)
);

create table SubTableVariable (
  MainTable varchar(20) not null,
  SubTable varchar(20) not null,
  Variable varchar(20) not null,
  ValueSet varchar(30),
  VariableType varchar(1) not null,
  StoreColumnNo integer not null,
  SortCode varchar(20),
  DefaultInGui varchar(1),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (MainTable, SubTable, Variable)
);

create table TextCatalog (
  TextCatalogNo integer not null,
  TextType varchar(30) not null,
  PresText varchar(100) not null,
  Description varchar(200),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (TextCatalogNo)
);

create table TimeScale (
  TimeScale varchar(20) not null,
  PresText varchar(80) not null,
  TimeScalePres varchar(1),
  Regular varchar(1) not null,
  TimeUnit varchar(1) not null,
  Frequency integer,
  StoreFormat varchar(20) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (TimeScale)
);

create table VSValue (
  ValueSet varchar(30) not null,
  ValuePool varchar(20) not null,
  ValueCode varchar(400) not null,
  SortCode varchar(20),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (ValueSet, ValuePool, ValueCode)
);

create table Value (
  ValuePool varchar(20) not null,
  ValueCode varchar(400) not null,
  SortCode varchar(20) not null,
  Unit varchar(30),
  ValueTextS varchar(250),
  ValueTextL varchar(1100),
  MetaId varchar(100),
  Footnote varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (ValuePool, ValueCode)
);

create table ValueGroup (
  Grouping varchar(30) not null,
  GroupCode varchar(20) not null,
  ValueCode varchar(400) not null,
  ValuePool varchar(20) not null,
  GroupLevel numeric not null,
  ValueLevel numeric not null,
  SortCode varchar(20),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Grouping, GroupCode, ValueCode)
);

create table ValuePool (
  ValuePool varchar(20) not null,
  ValuePoolAlias varchar(20),
  PresText varchar(80),
  Description varchar(200) not null,
  ValueTextExists varchar(1) not null,
  ValuePres varchar(1) not null,
  MetaId varchar(100),
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (ValuePool)
);

create table ValueSet (
  ValueSet varchar(30) not null,
  PresText varchar(80),
  Description varchar(200) not null,
  ValuePool varchar(20) not null,
  ValuePres varchar(1) not null,
  GeoAreaNo integer,
  MetaId varchar(100),
  SortCodeExists varchar(1) not null,
  Footnote varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  EliminationCode varchar(20),
  EliminationMethod varchar(20),
  primary key (ValueSet)
);

create table ValueSetGrouping (
  ValueSet varchar(30) not null,
  Grouping varchar(30) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (ValueSet, Grouping)
);

create table Variable (
  Variable varchar(20) not null,
  PresText varchar(80) not null,
  VariableInfo varchar(200),
  MetaId varchar(100),
  Footnote varchar(1) not null,
  UserId varchar(20) not null,
  LogDate timestamp not null,
  primary key (Variable)
);



create table Attribute_ENG (
  MainTable varchar(20),
  Attribute varchar(20),
  PresText varchar(25),
  Description varchar(200)
);

create table Contents_ENG (
  MainTable varchar(20),
  Contents varchar(20),
  PresText varchar(250),
  PresTextS varchar(80),
  Unit varchar(60),
  RefPeriod varchar(80),
  BasePeriod varchar(20)
);

create table Footnote_ENG (
  FootnoteNo numeric,
  FootnoteText text
);

create table Grouping_ENG (
  Grouping varchar(30),
  PresText varchar(100),
  SortCode varchar(20)
);

create table GroupingLevel_ENG (
  Grouping varchar(30),
  LevelNo numeric,
  LevelText varchar(250)
);

create table Link_ENG (
  LinkId integer,
  Link varchar(250),
  LinkText varchar(250),
  SortCode varchar(20),
  Description varchar(200)
);

create table MainTable_ENG (
  MainTable varchar(20),
  PresText varchar(1000),
  PresTextS varchar(1000),
  ContentsVariable varchar(80)
);

create table MenuSelection_ENG (
  Menu varchar(80),
  Selection varchar(80),
  PresText varchar(100),
  PresTextS varchar(20),
  Description varchar(200),
  SortCode varchar(20),
  Presentation varchar(1)
);

create table Organization_ENG (
  OrganizationCode varchar(20),
  OrganizationName varchar(60),
  Department varchar(60),
  Unit varchar(60),
  WebAddress varchar(100)
);

create table SpecialCharacter_ENG (
  CharacterType varchar(2),
  PresCharacter varchar(20),
  PresText varchar(200)
);

create table SubTable_ENG (
  MainTable varchar(20),
  SubTable varchar(20),
  PresText varchar(250)
);

create table TextCatalog_ENG (
  TextCatalogNo integer,
  TextType varchar(30),
  PresText varchar(100),
  Description varchar(200)
);

create table TimeScale_ENG (
  TimeScale varchar(20),
  PresText varchar(80)
);

create table VSValue_ENG (
  ValueSet varchar(30),
  ValuePool varchar(20),
  ValueCode varchar(400),
  SortCode varchar(20)
);

create table Value_ENG (
  ValuePool varchar(20),
  ValueCode varchar(400),
  SortCode varchar(20),
  Unit varchar(30),
  ValueTextS varchar(250),
  ValueTextL varchar(1100)
);

create table ValueGroup_ENG (
  Grouping varchar(30),
  GroupCode varchar(20),
  ValueCode varchar(400),
  SortCode varchar(20)
);

create table ValuePool_ENG (
  ValuePool varchar(20),
  ValuePoolAlias varchar(20),
  PresText varchar(80)
);

create table ValueSet_ENG (
  ValueSet varchar(30),
  PresText varchar(80),
  Description varchar(200)
);

create table Variable_ENG (
  Variable varchar(20),
  PresText varchar(80)
);

create table TEST011 (BY varchar(400), KOEN varchar(400), TID varchar(20), ANTAL numeric);
create table TEST021 (BY varchar(400), TID varchar(20), ANTAL numeric);
create table TEST031 (ALDER varchar(400), KOEN varchar(400), TID varchar(20), ANTAL numeric);
create table TEST041 (DRIV varchar(400), TID varchar(20), ANTAL numeric);
create table TEST051 (NATION varchar(400), TID varchar(20), ANTAL numeric);
create table TEST061 (MATERIALE varchar(400), BY varchar(400), TID varchar(20), ANTAL numeric);
create table NY11 (BY varchar(400), KOEN varchar(400), TID varchar(20), ANTAL numeric);

copy MetabaseInfo (Model, ModelVersion, DatabaseRole) from stdin;
MACRO	2.4	Production
\.

copy MetaAdm (Property, Value, Description, UserId, LogDate) from stdin;
DATANOTAVAILABLE	1	\N	sample	2026-12-01 08:00:00
DATANOTESUM	4	\N	sample	2026-12-01 08:00:00
DATASYMBOLNIL	2	\N	sample	2026-12-01 08:00:00
DATASYMBOLSUM	3	\N	sample	2026-12-01 08:00:00
DEFAULTCODEMISSINGLINE	1	\N	sample	2026-12-01 08:00:00
MENULEVELS	4	\N	sample	2026-12-01 08:00:00
\.

copy SpecialCharacter (CharacterType, PresCharacter, AggregPossible, DataCellPres, DataCellFilled, PresText, UserId, LogDate) from stdin;
1	..	N	N	V	Tal ikke tilgængelige	sample	2026-12-01 08:00:00
2	-	Y	N	V	Nul	sample	2026-12-01 08:00:00
3	.	N	N	V	Kan ikke forekomme	sample	2026-12-01 08:00:00
4	*	Y	Y	V	Note	sample	2026-12-01 08:00:00
\.

copy SpecialCharacter_ENG (CharacterType, PresCharacter, PresText) from stdin;
1	..	[en] Tal ikke tilgængelige
2	-	[en] Nul
3	.	[en] Kan ikke forekomme
4	*	[en] Note
\.

copy Organization (OrganizationCode, OrganizationName, Department, Unit, WebAddress, MetaId, UserId, LogDate) from stdin;
TEST	Testorganisation (fiktive tal)	\N	\N	www.example.com	\N	sample	2026-12-01 08:00:00
\.

copy Organization_ENG (OrganizationCode, OrganizationName, Department, Unit, WebAddress) from stdin;
TEST	Testorganisation (fiktive tal)	\N	\N	www.example.com
\.

copy Person (PersonCode, OrganizationCode, Forename, Surname, PhonePrefix, PhoneNo, FaxNo, Email, UserId, LogDate) from stdin;
P1	TEST	Test	Kontakt	+45	00000000	\N	test@example.com	sample	2026-12-01 08:00:00
\.

copy TextCatalog (TextCatalogNo, TextType, PresText, Description, UserId, LogDate) from stdin;
1	CONTENTVARIABLE	indhold	\N	sample	2026-12-01 08:00:00
\.

copy TextCatalog_ENG (TextCatalogNo, TextType, PresText, Description) from stdin;
1	CONTENTVARIABLE	[en] indhold	\N
\.

copy DataStorage (ProductCode, ServerName, DatabaseName, UserId, LogDate) from stdin;
STAT	pg	cnmm	sample	2026-12-01 08:00:00
\.

copy MenuSelection (Menu, Selection, PresText, PresTextS, Description, LevelNo, SortCode, Presentation, MetaId, UserId, LogDate) from stdin;
START	1	Befolkning	\N	\N	1	Befolkning	A	\N	sample	2026-12-01 08:00:00
1	1-0	Øvrige	\N	\N	2	Øvrige	A	\N	sample	2026-12-01 08:00:00
1-0	1-0-0	Øvrige	\N	\N	3	Øvrige	A	\N	sample	2026-12-01 08:00:00
1-0-0	TEST01	Indbyggere efter by, køn og tid	\N	\N	4	TEST01	A	\N	sample	2026-12-01 08:00:00
1-0-0	TEST02	Fødte efter by og tid	\N	\N	4	TEST02	A	\N	sample	2026-12-01 08:00:00
START	2	Arbejde	\N	\N	1	Arbejde	A	\N	sample	2026-12-01 08:00:00
2	2-0	Øvrige	\N	\N	2	Øvrige	A	\N	sample	2026-12-01 08:00:00
2-0	2-0-0	Øvrige	\N	\N	3	Øvrige	A	\N	sample	2026-12-01 08:00:00
2-0-0	TEST03	Ledige efter alder, køn og tid	\N	\N	4	TEST03	A	\N	sample	2026-12-01 08:00:00
START	3	Transport	\N	\N	1	Transport	A	\N	sample	2026-12-01 08:00:00
3	3-0	Øvrige	\N	\N	2	Øvrige	A	\N	sample	2026-12-01 08:00:00
3-0	3-0-0	Øvrige	\N	\N	3	Øvrige	A	\N	sample	2026-12-01 08:00:00
3-0-0	TEST04	Nye personbiler efter drivmiddel og tid	\N	\N	4	TEST04	A	\N	sample	2026-12-01 08:00:00
START	4	Turisme	\N	\N	1	Turisme	A	\N	sample	2026-12-01 08:00:00
4	4-0	Øvrige	\N	\N	2	Øvrige	A	\N	sample	2026-12-01 08:00:00
4-0	4-0-0	Øvrige	\N	\N	3	Øvrige	A	\N	sample	2026-12-01 08:00:00
4-0-0	TEST05	Overnatninger på hoteller efter gæsternes nationalitet og tid	\N	\N	4	TEST05	A	\N	sample	2026-12-01 08:00:00
START	5	Kultur	\N	\N	1	Kultur	A	\N	sample	2026-12-01 08:00:00
5	5-0	Øvrige	\N	\N	2	Øvrige	A	\N	sample	2026-12-01 08:00:00
5-0	5-0-0	Øvrige	\N	\N	3	Øvrige	A	\N	sample	2026-12-01 08:00:00
5-0-0	TEST06	Udlån fra biblioteker efter materiale, by og tid	\N	\N	4	TEST06	A	\N	sample	2026-12-01 08:00:00
1-0-0	NY1	Ny tabel 1: Indbyggere efter by, køn og tid	\N	\N	4	NY1	A	\N	sample	2026-12-01 08:00:00
\.

copy MenuSelection_ENG (Menu, Selection, PresText, PresTextS, Description, SortCode, Presentation) from stdin;
START	1	[en] Befolkning	\N	\N	Befolkning	A
1	1-0	[en] Øvrige	\N	\N	Øvrige	A
1-0	1-0-0	[en] Øvrige	\N	\N	Øvrige	A
1-0-0	TEST01	[en] Indbyggere efter by, køn og tid	\N	\N	TEST01	A
1-0-0	TEST02	[en] Fødte efter by og tid	\N	\N	TEST02	A
START	2	[en] Arbejde	\N	\N	Arbejde	A
2	2-0	[en] Øvrige	\N	\N	Øvrige	A
2-0	2-0-0	[en] Øvrige	\N	\N	Øvrige	A
2-0-0	TEST03	[en] Ledige efter alder, køn og tid	\N	\N	TEST03	A
START	3	[en] Transport	\N	\N	Transport	A
3	3-0	[en] Øvrige	\N	\N	Øvrige	A
3-0	3-0-0	[en] Øvrige	\N	\N	Øvrige	A
3-0-0	TEST04	[en] Nye personbiler efter drivmiddel og tid	\N	\N	TEST04	A
START	4	[en] Turisme	\N	\N	Turisme	A
4	4-0	[en] Øvrige	\N	\N	Øvrige	A
4-0	4-0-0	[en] Øvrige	\N	\N	Øvrige	A
4-0-0	TEST05	[en] Overnatninger på hoteller efter gæsternes nationalitet og tid	\N	\N	TEST05	A
START	5	[en] Kultur	\N	\N	Kultur	A
5	5-0	[en] Øvrige	\N	\N	Øvrige	A
5-0	5-0-0	[en] Øvrige	\N	\N	Øvrige	A
5-0-0	TEST06	[en] Udlån fra biblioteker efter materiale, by og tid	\N	\N	TEST06	A
1-0-0	NY1	[en] Ny tabel 1: Indbyggere efter by, køn og tid	\N	\N	NY1	A
\.

copy TimeScale (TimeScale, PresText, TimeScalePres, Regular, TimeUnit, Frequency, StoreFormat, UserId, LogDate) from stdin;
T1	år	N	Y	Y	1	yyyy	sample	2026-12-01 08:00:00
T2	kvartal	N	Y	Q	4	yyyyKq	sample	2026-12-01 08:00:00
T3	måned	N	Y	M	12	yyyyMmm	sample	2026-12-01 08:00:00
\.

copy TimeScale_ENG (TimeScale, PresText) from stdin;
T1	[en] år
T2	[en] kvartal
T3	[en] måned
\.

copy MainTable (MainTable, TableStatus, PresText, PresTextS, ContentsVariable, TableId, PresCategory, FirstPublished, SpecCharExists, SubjectCode, MetaId, ProductCode, TimeScale, UserId, LogDate) from stdin;
TEST01	A	Indbyggere efter by, køn og tid	\N	\N	TEST01	O	\N	N	1	\N	STAT	T1	sample	2026-12-01 08:00:00
TEST02	A	Fødte efter by og tid	\N	\N	TEST02	O	\N	N	1	\N	STAT	T2	sample	2026-12-01 08:00:00
TEST03	A	Ledige efter alder, køn og tid	\N	\N	TEST03	O	\N	N	2	\N	STAT	T3	sample	2026-12-01 08:00:00
TEST04	A	Nye personbiler efter drivmiddel og tid	\N	\N	TEST04	O	\N	N	3	\N	STAT	T1	sample	2026-12-01 08:00:00
TEST05	A	Overnatninger på hoteller efter gæsternes nationalitet og tid	\N	\N	TEST05	O	\N	N	4	\N	STAT	T3	sample	2026-12-01 08:00:00
TEST06	A	Udlån fra biblioteker efter materiale, by og tid	\N	\N	TEST06	O	\N	N	5	\N	STAT	T1	sample	2026-12-01 08:00:00
NY1	A	Ny tabel 1: Indbyggere efter by, køn og tid	\N	\N	NY1	O	\N	N	1	\N	STAT	T1	sample	2026-12-01 08:00:00
\.

copy MainTable_ENG (MainTable, PresText, PresTextS, ContentsVariable) from stdin;
TEST01	[en] Indbyggere efter by, køn og tid	\N	\N
TEST02	[en] Fødte efter by og tid	\N	\N
TEST03	[en] Ledige efter alder, køn og tid	\N	\N
TEST04	[en] Nye personbiler efter drivmiddel og tid	\N	\N
TEST05	[en] Overnatninger på hoteller efter gæsternes nationalitet og tid	\N	\N
TEST06	[en] Udlån fra biblioteker efter materiale, by og tid	\N	\N
NY1	[en] Ny tabel 1: Indbyggere efter by, køn og tid	\N	\N
\.

copy SecondaryLanguage (MainTable, Language, CompletelyTranslated, Published, UserId, LogDate) from stdin;
TEST01	en	Y	Y	sample	2026-12-01 08:00:00
TEST02	en	Y	Y	sample	2026-12-01 08:00:00
TEST03	en	Y	Y	sample	2026-12-01 08:00:00
TEST04	en	Y	Y	sample	2026-12-01 08:00:00
TEST05	en	Y	Y	sample	2026-12-01 08:00:00
TEST06	en	Y	Y	sample	2026-12-01 08:00:00
NY1	en	Y	Y	sample	2026-12-01 08:00:00
\.

copy MainTablePerson (MainTable, PersonCode, RolePerson, UserId, LogDate) from stdin;
TEST01	P1	M	sample	2026-12-01 08:00:00
TEST01	P1	C	sample	2026-12-01 08:00:00
TEST01	P1	U	sample	2026-12-01 08:00:00
TEST02	P1	M	sample	2026-12-01 08:00:00
TEST02	P1	C	sample	2026-12-01 08:00:00
TEST02	P1	U	sample	2026-12-01 08:00:00
TEST03	P1	M	sample	2026-12-01 08:00:00
TEST03	P1	C	sample	2026-12-01 08:00:00
TEST03	P1	U	sample	2026-12-01 08:00:00
TEST04	P1	M	sample	2026-12-01 08:00:00
TEST04	P1	C	sample	2026-12-01 08:00:00
TEST04	P1	U	sample	2026-12-01 08:00:00
TEST05	P1	M	sample	2026-12-01 08:00:00
TEST05	P1	C	sample	2026-12-01 08:00:00
TEST05	P1	U	sample	2026-12-01 08:00:00
TEST06	P1	M	sample	2026-12-01 08:00:00
TEST06	P1	C	sample	2026-12-01 08:00:00
TEST06	P1	U	sample	2026-12-01 08:00:00
NY1	P1	M	sample	2026-12-01 08:00:00
NY1	P1	C	sample	2026-12-01 08:00:00
NY1	P1	U	sample	2026-12-01 08:00:00
\.

copy Contents (MainTable, Contents, PresText, PresTextS, PresCode, Copyright, StatAuthority, Producer, LastUpdated, Published, Unit, PresDecimals, PresCellsZero, PresMissingLine, AggregPossible, RefPeriod, StockFA, BasePeriod, CFPrices, DayAdj, SeasAdj, FootnoteContents, FootnoteVariable, FootnoteValue, FootnoteTime, StoreColumnNo, StoreFormat, StoreNoChar, StoreDecimals, MetaId, UserId, LogDate) from stdin;
TEST01	ANTAL	Indbyggere	Indbyggere	A1	1	TEST	TEST	2025-07-01 08:00:00	2025-07-01 08:00:00	antal	0	Y	\N	Y	\N	S	\N	\N	N	N	N	N	N	N	4	N	12	0	\N	sample	2026-12-01 08:00:00
TEST02	ANTAL	Fødte	Fødte	A1	1	TEST	TEST	2025-07-01 08:00:00	2025-07-01 08:00:00	antal	0	Y	\N	Y	\N	S	\N	\N	N	N	N	N	N	N	3	N	12	0	\N	sample	2026-12-01 08:00:00
TEST03	ANTAL	Ledige	Ledige	A1	1	TEST	TEST	2025-07-01 08:00:00	2025-07-01 08:00:00	antal	0	Y	\N	Y	\N	S	\N	\N	N	N	N	N	N	N	4	N	12	0	\N	sample	2026-12-01 08:00:00
TEST04	ANTAL	Nye personbiler	Nye personbiler	A1	1	TEST	TEST	2025-07-01 08:00:00	2025-07-01 08:00:00	antal	0	Y	\N	Y	\N	S	\N	\N	N	N	N	N	N	N	3	N	12	0	\N	sample	2026-12-01 08:00:00
TEST05	ANTAL	Overnatninger på hoteller	Overnatninger på hoteller	A1	1	TEST	TEST	2025-07-01 08:00:00	2025-07-01 08:00:00	antal	0	Y	\N	Y	\N	S	\N	\N	N	N	N	N	N	N	3	N	12	0	\N	sample	2026-12-01 08:00:00
TEST06	ANTAL	Udlån fra biblioteker	Udlån fra biblioteker	A1	1	TEST	TEST	2025-07-01 08:00:00	2025-07-01 08:00:00	antal	0	Y	\N	Y	\N	S	\N	\N	N	N	N	N	N	N	4	N	12	0	\N	sample	2026-12-01 08:00:00
NY1	ANTAL	Ny tabel 1: Indbyggere	Ny tabel 1: Indbyggere	A1	1	TEST	TEST	2025-07-01 08:00:00	2025-07-01 08:00:00	antal	0	Y	\N	Y	\N	S	\N	\N	N	N	N	N	N	N	4	N	12	0	\N	sample	2026-12-01 08:00:00
\.

copy Contents_ENG (MainTable, Contents, PresText, PresTextS, Unit, RefPeriod, BasePeriod) from stdin;
TEST01	ANTAL	[en] Indbyggere	[en] Indbyggere	antal	\N	\N
TEST02	ANTAL	[en] Fødte	[en] Fødte	antal	\N	\N
TEST03	ANTAL	[en] Ledige	[en] Ledige	antal	\N	\N
TEST04	ANTAL	[en] Nye personbiler	[en] Nye personbiler	antal	\N	\N
TEST05	ANTAL	[en] Overnatninger på hoteller	[en] Overnatninger på hoteller	antal	\N	\N
TEST06	ANTAL	[en] Udlån fra biblioteker	[en] Udlån fra biblioteker	antal	\N	\N
NY1	ANTAL	[en] Ny tabel 1: Indbyggere	[en] Ny tabel 1: Indbyggere	antal	\N	\N
\.

copy ContentsTime (MainTable, Contents, TimePeriod, UserId, LogDate) from stdin;
TEST01	ANTAL	2015	sample	2026-12-01 08:00:00
TEST01	ANTAL	2016	sample	2026-12-01 08:00:00
TEST01	ANTAL	2017	sample	2026-12-01 08:00:00
TEST01	ANTAL	2018	sample	2026-12-01 08:00:00
TEST01	ANTAL	2019	sample	2026-12-01 08:00:00
TEST01	ANTAL	2020	sample	2026-12-01 08:00:00
TEST01	ANTAL	2021	sample	2026-12-01 08:00:00
TEST01	ANTAL	2022	sample	2026-12-01 08:00:00
TEST01	ANTAL	2023	sample	2026-12-01 08:00:00
TEST01	ANTAL	2024	sample	2026-12-01 08:00:00
TEST01	ANTAL	2025	sample	2026-12-01 08:00:00
TEST02	ANTAL	2020K1	sample	2026-12-01 08:00:00
TEST02	ANTAL	2020K2	sample	2026-12-01 08:00:00
TEST02	ANTAL	2020K3	sample	2026-12-01 08:00:00
TEST02	ANTAL	2020K4	sample	2026-12-01 08:00:00
TEST02	ANTAL	2021K1	sample	2026-12-01 08:00:00
TEST02	ANTAL	2021K2	sample	2026-12-01 08:00:00
TEST02	ANTAL	2021K3	sample	2026-12-01 08:00:00
TEST02	ANTAL	2021K4	sample	2026-12-01 08:00:00
TEST02	ANTAL	2022K1	sample	2026-12-01 08:00:00
TEST02	ANTAL	2022K2	sample	2026-12-01 08:00:00
TEST02	ANTAL	2022K3	sample	2026-12-01 08:00:00
TEST02	ANTAL	2022K4	sample	2026-12-01 08:00:00
TEST02	ANTAL	2023K1	sample	2026-12-01 08:00:00
TEST02	ANTAL	2023K2	sample	2026-12-01 08:00:00
TEST02	ANTAL	2023K3	sample	2026-12-01 08:00:00
TEST02	ANTAL	2023K4	sample	2026-12-01 08:00:00
TEST02	ANTAL	2024K1	sample	2026-12-01 08:00:00
TEST02	ANTAL	2024K2	sample	2026-12-01 08:00:00
TEST02	ANTAL	2024K3	sample	2026-12-01 08:00:00
TEST02	ANTAL	2024K4	sample	2026-12-01 08:00:00
TEST02	ANTAL	2025K1	sample	2026-12-01 08:00:00
TEST02	ANTAL	2025K2	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M01	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M02	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M03	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M04	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M05	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M06	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M07	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M08	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M09	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M10	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M11	sample	2026-12-01 08:00:00
TEST03	ANTAL	2023M12	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M01	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M02	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M03	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M04	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M05	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M06	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M07	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M08	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M09	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M10	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M11	sample	2026-12-01 08:00:00
TEST03	ANTAL	2024M12	sample	2026-12-01 08:00:00
TEST03	ANTAL	2025M01	sample	2026-12-01 08:00:00
TEST03	ANTAL	2025M02	sample	2026-12-01 08:00:00
TEST03	ANTAL	2025M03	sample	2026-12-01 08:00:00
TEST03	ANTAL	2025M04	sample	2026-12-01 08:00:00
TEST03	ANTAL	2025M05	sample	2026-12-01 08:00:00
TEST03	ANTAL	2025M06	sample	2026-12-01 08:00:00
TEST04	ANTAL	2010	sample	2026-12-01 08:00:00
TEST04	ANTAL	2011	sample	2026-12-01 08:00:00
TEST04	ANTAL	2012	sample	2026-12-01 08:00:00
TEST04	ANTAL	2013	sample	2026-12-01 08:00:00
TEST04	ANTAL	2014	sample	2026-12-01 08:00:00
TEST04	ANTAL	2015	sample	2026-12-01 08:00:00
TEST04	ANTAL	2016	sample	2026-12-01 08:00:00
TEST04	ANTAL	2017	sample	2026-12-01 08:00:00
TEST04	ANTAL	2018	sample	2026-12-01 08:00:00
TEST04	ANTAL	2019	sample	2026-12-01 08:00:00
TEST04	ANTAL	2020	sample	2026-12-01 08:00:00
TEST04	ANTAL	2021	sample	2026-12-01 08:00:00
TEST04	ANTAL	2022	sample	2026-12-01 08:00:00
TEST04	ANTAL	2023	sample	2026-12-01 08:00:00
TEST04	ANTAL	2024	sample	2026-12-01 08:00:00
TEST04	ANTAL	2025	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M01	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M02	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M03	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M04	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M05	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M06	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M07	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M08	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M09	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M10	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M11	sample	2026-12-01 08:00:00
TEST05	ANTAL	2024M12	sample	2026-12-01 08:00:00
TEST05	ANTAL	2025M01	sample	2026-12-01 08:00:00
TEST05	ANTAL	2025M02	sample	2026-12-01 08:00:00
TEST05	ANTAL	2025M03	sample	2026-12-01 08:00:00
TEST05	ANTAL	2025M04	sample	2026-12-01 08:00:00
TEST05	ANTAL	2025M05	sample	2026-12-01 08:00:00
TEST05	ANTAL	2025M06	sample	2026-12-01 08:00:00
TEST06	ANTAL	2018	sample	2026-12-01 08:00:00
TEST06	ANTAL	2019	sample	2026-12-01 08:00:00
TEST06	ANTAL	2020	sample	2026-12-01 08:00:00
TEST06	ANTAL	2021	sample	2026-12-01 08:00:00
TEST06	ANTAL	2022	sample	2026-12-01 08:00:00
TEST06	ANTAL	2023	sample	2026-12-01 08:00:00
TEST06	ANTAL	2024	sample	2026-12-01 08:00:00
TEST06	ANTAL	2025	sample	2026-12-01 08:00:00
NY1	ANTAL	2015	sample	2026-12-01 08:00:00
NY1	ANTAL	2016	sample	2026-12-01 08:00:00
NY1	ANTAL	2017	sample	2026-12-01 08:00:00
NY1	ANTAL	2018	sample	2026-12-01 08:00:00
NY1	ANTAL	2019	sample	2026-12-01 08:00:00
NY1	ANTAL	2020	sample	2026-12-01 08:00:00
NY1	ANTAL	2021	sample	2026-12-01 08:00:00
NY1	ANTAL	2022	sample	2026-12-01 08:00:00
NY1	ANTAL	2023	sample	2026-12-01 08:00:00
NY1	ANTAL	2024	sample	2026-12-01 08:00:00
NY1	ANTAL	2025	sample	2026-12-01 08:00:00
\.

copy SubTable (MainTable, SubTable, PresText, CleanTable, UserId, LogDate) from stdin;
TEST01	1	Alle	Y	sample	2026-12-01 08:00:00
TEST02	1	Alle	Y	sample	2026-12-01 08:00:00
TEST03	1	Alle	Y	sample	2026-12-01 08:00:00
TEST04	1	Alle	Y	sample	2026-12-01 08:00:00
TEST05	1	Alle	Y	sample	2026-12-01 08:00:00
TEST06	1	Alle	Y	sample	2026-12-01 08:00:00
NY1	1	Alle	Y	sample	2026-12-01 08:00:00
\.

copy SubTable_ENG (MainTable, SubTable, PresText) from stdin;
TEST01	1	[en] Alle
TEST02	1	[en] Alle
TEST03	1	[en] Alle
TEST04	1	[en] Alle
TEST05	1	[en] Alle
TEST06	1	[en] Alle
NY1	1	[en] Alle
\.

copy Variable (Variable, PresText, VariableInfo, MetaId, Footnote, UserId, LogDate) from stdin;
BY	by	\N	\N	N	sample	2026-12-01 08:00:00
KOEN	køn	\N	\N	N	sample	2026-12-01 08:00:00
TID	tid	\N	\N	N	sample	2026-12-01 08:00:00
ALDER	alder	\N	\N	N	sample	2026-12-01 08:00:00
DRIV	drivmiddel	\N	\N	N	sample	2026-12-01 08:00:00
NATION	nationalitet	\N	\N	N	sample	2026-12-01 08:00:00
MATERIALE	materiale	\N	\N	N	sample	2026-12-01 08:00:00
\.

copy Variable_ENG (Variable, PresText) from stdin;
BY	[en] by
KOEN	[en] køn
TID	[en] tid
ALDER	[en] alder
DRIV	[en] drivmiddel
NATION	[en] nationalitet
MATERIALE	[en] materiale
\.

copy ValuePool (ValuePool, ValuePoolAlias, PresText, Description, ValueTextExists, ValuePres, MetaId, UserId, LogDate) from stdin;
VS1	\N	by	by	L	T	\N	sample	2026-12-01 08:00:00
VS2	\N	køn	køn	L	T	\N	sample	2026-12-01 08:00:00
VS3	\N	alder	alder	L	T	\N	sample	2026-12-01 08:00:00
VS4	\N	drivmiddel	drivmiddel	L	T	\N	sample	2026-12-01 08:00:00
VS5	\N	nationalitet	nationalitet	L	T	\N	sample	2026-12-01 08:00:00
VS6	\N	materiale	materiale	L	T	\N	sample	2026-12-01 08:00:00
\.

copy ValuePool_ENG (ValuePool, ValuePoolAlias, PresText) from stdin;
VS1	\N	[en] by
VS2	\N	[en] køn
VS3	\N	[en] alder
VS4	\N	[en] drivmiddel
VS5	\N	[en] nationalitet
VS6	\N	[en] materiale
\.

copy ValueSet (ValueSet, PresText, Description, ValuePool, ValuePres, GeoAreaNo, MetaId, SortCodeExists, Footnote, EliminationCode, EliminationMethod, UserId, LogDate) from stdin;
VS1	by	by	VS1	T	\N	\N	Y	N	\N	N	sample	2026-12-01 08:00:00
VS2	køn	køn	VS2	T	\N	\N	Y	N	\N	N	sample	2026-12-01 08:00:00
VS3	alder	alder	VS3	T	\N	\N	Y	N	\N	N	sample	2026-12-01 08:00:00
VS4	drivmiddel	drivmiddel	VS4	T	\N	\N	Y	N	\N	N	sample	2026-12-01 08:00:00
VS5	nationalitet	nationalitet	VS5	T	\N	\N	Y	N	\N	N	sample	2026-12-01 08:00:00
VS6	materiale	materiale	VS6	T	\N	\N	Y	N	\N	N	sample	2026-12-01 08:00:00
\.

copy ValueSet_ENG (ValueSet, PresText, Description) from stdin;
VS1	[en] by	[en] by
VS2	[en] køn	[en] køn
VS3	[en] alder	[en] alder
VS4	[en] drivmiddel	[en] drivmiddel
VS5	[en] nationalitet	[en] nationalitet
VS6	[en] materiale	[en] materiale
\.

copy Value (ValuePool, ValueCode, SortCode, Unit, ValueTextS, ValueTextL, MetaId, Footnote, UserId, LogDate) from stdin;
VS1	001	000000	\N	\N	Nordby	\N	N	sample	2026-12-01 08:00:00
VS1	002	000001	\N	\N	Sydby	\N	N	sample	2026-12-01 08:00:00
VS1	003	000002	\N	\N	Østby	\N	N	sample	2026-12-01 08:00:00
VS1	004	000003	\N	\N	Vestby	\N	N	sample	2026-12-01 08:00:00
VS2	001	000000	\N	\N	Mænd	\N	N	sample	2026-12-01 08:00:00
VS2	002	000001	\N	\N	Kvinder	\N	N	sample	2026-12-01 08:00:00
VS3	001	000000	\N	\N	16-24 år	\N	N	sample	2026-12-01 08:00:00
VS3	002	000001	\N	\N	25-39 år	\N	N	sample	2026-12-01 08:00:00
VS3	003	000002	\N	\N	40-59 år	\N	N	sample	2026-12-01 08:00:00
VS3	004	000003	\N	\N	60 år og derover	\N	N	sample	2026-12-01 08:00:00
VS4	001	000000	\N	\N	Benzin	\N	N	sample	2026-12-01 08:00:00
VS4	002	000001	\N	\N	Diesel	\N	N	sample	2026-12-01 08:00:00
VS4	003	000002	\N	\N	El	\N	N	sample	2026-12-01 08:00:00
VS4	004	000003	\N	\N	Brint	\N	N	sample	2026-12-01 08:00:00
VS5	001	000000	\N	\N	Danmark	\N	N	sample	2026-12-01 08:00:00
VS5	002	000001	\N	\N	Tyskland	\N	N	sample	2026-12-01 08:00:00
VS5	003	000002	\N	\N	Sverige	\N	N	sample	2026-12-01 08:00:00
VS5	004	000003	\N	\N	Norge	\N	N	sample	2026-12-01 08:00:00
VS5	005	000004	\N	\N	Japan	\N	N	sample	2026-12-01 08:00:00
VS6	001	000000	\N	\N	Bøger	\N	N	sample	2026-12-01 08:00:00
VS6	002	000001	\N	\N	Lydbøger	\N	N	sample	2026-12-01 08:00:00
VS6	003	000002	\N	\N	Film	\N	N	sample	2026-12-01 08:00:00
VS6	004	000003	\N	\N	Musik	\N	N	sample	2026-12-01 08:00:00
\.

copy Value_ENG (ValuePool, ValueCode, SortCode, Unit, ValueTextS, ValueTextL) from stdin;
VS1	001	000000	\N	\N	[en] Nordby
VS1	002	000001	\N	\N	[en] Sydby
VS1	003	000002	\N	\N	[en] Østby
VS1	004	000003	\N	\N	[en] Vestby
VS2	001	000000	\N	\N	[en] Mænd
VS2	002	000001	\N	\N	[en] Kvinder
VS3	001	000000	\N	\N	[en] 16-24 år
VS3	002	000001	\N	\N	[en] 25-39 år
VS3	003	000002	\N	\N	[en] 40-59 år
VS3	004	000003	\N	\N	[en] 60 år og derover
VS4	001	000000	\N	\N	[en] Benzin
VS4	002	000001	\N	\N	[en] Diesel
VS4	003	000002	\N	\N	[en] El
VS4	004	000003	\N	\N	[en] Brint
VS5	001	000000	\N	\N	[en] Danmark
VS5	002	000001	\N	\N	[en] Tyskland
VS5	003	000002	\N	\N	[en] Sverige
VS5	004	000003	\N	\N	[en] Norge
VS5	005	000004	\N	\N	[en] Japan
VS6	001	000000	\N	\N	[en] Bøger
VS6	002	000001	\N	\N	[en] Lydbøger
VS6	003	000002	\N	\N	[en] Film
VS6	004	000003	\N	\N	[en] Musik
\.

copy VSValue (ValueSet, ValuePool, ValueCode, SortCode, UserId, LogDate) from stdin;
VS1	VS1	001	000000	sample	2026-12-01 08:00:00
VS1	VS1	002	000001	sample	2026-12-01 08:00:00
VS1	VS1	003	000002	sample	2026-12-01 08:00:00
VS1	VS1	004	000003	sample	2026-12-01 08:00:00
VS2	VS2	001	000000	sample	2026-12-01 08:00:00
VS2	VS2	002	000001	sample	2026-12-01 08:00:00
VS3	VS3	001	000000	sample	2026-12-01 08:00:00
VS3	VS3	002	000001	sample	2026-12-01 08:00:00
VS3	VS3	003	000002	sample	2026-12-01 08:00:00
VS3	VS3	004	000003	sample	2026-12-01 08:00:00
VS4	VS4	001	000000	sample	2026-12-01 08:00:00
VS4	VS4	002	000001	sample	2026-12-01 08:00:00
VS4	VS4	003	000002	sample	2026-12-01 08:00:00
VS4	VS4	004	000003	sample	2026-12-01 08:00:00
VS5	VS5	001	000000	sample	2026-12-01 08:00:00
VS5	VS5	002	000001	sample	2026-12-01 08:00:00
VS5	VS5	003	000002	sample	2026-12-01 08:00:00
VS5	VS5	004	000003	sample	2026-12-01 08:00:00
VS5	VS5	005	000004	sample	2026-12-01 08:00:00
VS6	VS6	001	000000	sample	2026-12-01 08:00:00
VS6	VS6	002	000001	sample	2026-12-01 08:00:00
VS6	VS6	003	000002	sample	2026-12-01 08:00:00
VS6	VS6	004	000003	sample	2026-12-01 08:00:00
\.

copy VSValue_ENG (ValueSet, ValuePool, ValueCode, SortCode) from stdin;
VS1	VS1	001	000000
VS1	VS1	002	000001
VS1	VS1	003	000002
VS1	VS1	004	000003
VS2	VS2	001	000000
VS2	VS2	002	000001
VS3	VS3	001	000000
VS3	VS3	002	000001
VS3	VS3	003	000002
VS3	VS3	004	000003
VS4	VS4	001	000000
VS4	VS4	002	000001
VS4	VS4	003	000002
VS4	VS4	004	000003
VS5	VS5	001	000000
VS5	VS5	002	000001
VS5	VS5	003	000002
VS5	VS5	004	000003
VS5	VS5	005	000004
VS6	VS6	001	000000
VS6	VS6	002	000001
VS6	VS6	003	000002
VS6	VS6	004	000003
\.

copy SubTableVariable (MainTable, SubTable, Variable, ValueSet, VariableType, StoreColumnNo, SortCode, DefaultInGui, UserId, LogDate) from stdin;
TEST01	1	BY	VS1	V	1	\N	\N	sample	2026-12-01 08:00:00
TEST01	1	KOEN	VS2	V	2	\N	\N	sample	2026-12-01 08:00:00
TEST01	1	TID	\N	T	3	\N	\N	sample	2026-12-01 08:00:00
TEST02	1	BY	VS1	V	1	\N	\N	sample	2026-12-01 08:00:00
TEST02	1	TID	\N	T	2	\N	\N	sample	2026-12-01 08:00:00
TEST03	1	ALDER	VS3	V	1	\N	\N	sample	2026-12-01 08:00:00
TEST03	1	KOEN	VS2	V	2	\N	\N	sample	2026-12-01 08:00:00
TEST03	1	TID	\N	T	3	\N	\N	sample	2026-12-01 08:00:00
TEST04	1	DRIV	VS4	V	1	\N	\N	sample	2026-12-01 08:00:00
TEST04	1	TID	\N	T	2	\N	\N	sample	2026-12-01 08:00:00
TEST05	1	NATION	VS5	V	1	\N	\N	sample	2026-12-01 08:00:00
TEST05	1	TID	\N	T	2	\N	\N	sample	2026-12-01 08:00:00
TEST06	1	MATERIALE	VS6	V	1	\N	\N	sample	2026-12-01 08:00:00
TEST06	1	BY	VS1	V	2	\N	\N	sample	2026-12-01 08:00:00
TEST06	1	TID	\N	T	3	\N	\N	sample	2026-12-01 08:00:00
NY1	1	BY	VS1	V	1	\N	\N	sample	2026-12-01 08:00:00
NY1	1	KOEN	VS2	V	2	\N	\N	sample	2026-12-01 08:00:00
NY1	1	TID	\N	T	3	\N	\N	sample	2026-12-01 08:00:00
\.

copy TEST011 (BY, KOEN, TID, ANTAL) from stdin;
001	001	2023	52699
001	001	2024	34551
001	001	2025	50853
001	002	2023	38131
001	002	2024	77400
001	002	2025	54811
002	001	2023	46338
002	001	2024	4118
002	001	2025	61124
002	002	2023	46367
002	002	2024	8270
002	002	2025	5281
003	001	2023	30052
003	001	2024	62514
003	001	2025	37630
003	002	2023	9186
003	002	2024	87090
003	002	2025	50771
004	001	2023	88969
004	001	2024	98268
004	001	2025	2143
004	002	2023	29979
004	002	2024	63681
004	002	2025	75099
\.

copy TEST021 (BY, TID, ANTAL) from stdin;
001	2024K4	95763
001	2025K1	81335
001	2025K2	35555
002	2024K4	10827
002	2025K1	12781
002	2025K2	82519
003	2024K4	19179
003	2025K1	3250
003	2025K2	82426
004	2024K4	76615
004	2025K1	28993
004	2025K2	73387
\.

copy TEST031 (ALDER, KOEN, TID, ANTAL) from stdin;
001	001	2025M04	80981
001	001	2025M05	80076
001	001	2025M06	65297
001	002	2025M04	81555
001	002	2025M05	43613
001	002	2025M06	69622
002	001	2025M04	85023
002	001	2025M05	83461
002	001	2025M06	48643
002	002	2025M04	91762
002	002	2025M05	94887
002	002	2025M06	11923
003	001	2025M04	71234
003	001	2025M05	55204
003	001	2025M06	65168
003	002	2025M04	40483
003	002	2025M05	10568
003	002	2025M06	6369
004	001	2025M04	9830
004	001	2025M05	92329
004	001	2025M06	8612
004	002	2025M04	8518
004	002	2025M05	52057
004	002	2025M06	28695
\.

copy TEST041 (DRIV, TID, ANTAL) from stdin;
001	2023	88070
001	2024	74391
001	2025	95602
002	2023	28923
002	2024	63191
002	2025	66770
003	2023	33064
003	2024	50138
003	2025	77257
004	2023	65850
004	2024	12888
004	2025	98218
\.

copy TEST051 (NATION, TID, ANTAL) from stdin;
001	2025M04	54185
001	2025M05	46329
001	2025M06	30296
002	2025M04	8785
002	2025M05	46656
002	2025M06	33047
003	2025M04	79837
003	2025M05	15209
003	2025M06	74901
004	2025M04	54644
004	2025M05	81081
004	2025M06	76135
005	2025M04	70436
005	2025M05	89538
005	2025M06	24714
\.

copy TEST061 (MATERIALE, BY, TID, ANTAL) from stdin;
001	001	2023	77716
001	001	2024	46935
001	001	2025	21004
001	002	2023	79459
001	002	2024	68649
001	002	2025	31327
001	003	2023	49197
001	003	2024	47322
001	003	2025	19646
001	004	2023	68104
001	004	2024	60555
001	004	2025	19210
002	001	2023	3559
002	001	2024	54990
002	001	2025	83751
002	002	2023	5595
002	002	2024	80965
002	002	2025	6622
002	003	2023	54110
002	003	2024	58629
002	003	2025	56689
002	004	2023	71650
002	004	2024	53246
002	004	2025	96541
003	001	2023	14907
003	001	2024	4105
003	001	2025	40047
003	002	2023	68970
003	002	2024	40291
003	002	2025	43703
003	003	2023	65142
003	003	2024	38146
003	003	2025	13058
003	004	2023	96419
003	004	2024	92735
003	004	2025	20588
004	001	2023	4751
004	001	2024	3785
004	001	2025	28165
004	002	2023	17559
004	002	2024	63855
004	002	2025	17187
004	003	2023	83267
004	003	2024	4998
004	003	2025	27680
004	004	2023	53946
004	004	2024	17508
004	004	2025	28470
\.

copy NY11 (BY, KOEN, TID, ANTAL) from stdin;
001	001	2023	33135
001	001	2024	5034
001	001	2025	75855
001	002	2023	39939
001	002	2024	90720
001	002	2025	18050
002	001	2023	2651
002	001	2024	45949
002	001	2025	84736
002	002	2023	74921
002	002	2024	54478
002	002	2025	52734
003	001	2023	41496
003	001	2024	17230
003	001	2025	92539
003	002	2023	6571
003	002	2024	91820
003	002	2025	5815
004	001	2023	20421
004	001	2024	46463
004	001	2025	34256
004	002	2023	88627
004	002	2024	59225
004	002	2025	87381
\.

commit;
analyze;
