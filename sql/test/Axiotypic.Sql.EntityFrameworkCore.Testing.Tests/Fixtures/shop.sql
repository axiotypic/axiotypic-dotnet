-- shop.model.xml is the model.xml part of the DACPAC that Microsoft.Build.Sql 2.4.0 built from this file, for SQL
-- Server 2022 (the Sql160 provider). Build it again after a change here.
create schema shop;
go
create table shop.customer
(
    id   int identity not null constraint pk_customer primary key,
    name varchar(100) not null
);
go
create table shop.[order]
(
    id          int identity      not null constraint pk_order primary key,
    reference   varchar(20)       not null,
    total       decimal(9, 2)     not null,
    placed      datetimeoffset(7) not null,
    customer_id int               not null constraint fk_order_customer references shop.customer (id) on delete cascade,
    note        nvarchar(max)     null
);
go
create view shop.order_total as
select customer_id, sum(total) as total from shop.[order] group by customer_id;
