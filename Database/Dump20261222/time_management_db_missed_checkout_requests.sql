-- MySQL dump 10.13  Distrib 8.0.46, for Win64 (x86_64)
--
-- Host: localhost    Database: time_management_db
-- ------------------------------------------------------
-- Server version	8.0.46

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `missed_checkout_requests`
--

DROP TABLE IF EXISTS `missed_checkout_requests`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `missed_checkout_requests` (
  `request_id` int NOT NULL AUTO_INCREMENT,
  `attendance_id` int NOT NULL,
  `user_id` int NOT NULL,
  `manager_id` int NOT NULL,
  `attendance_date` date NOT NULL,
  `reason` varchar(500) NOT NULL,
  `request_status` enum('Pending','Approved','Rejected') NOT NULL DEFAULT 'Pending',
  `actual_check_out` time DEFAULT NULL,
  `rejected_attendance_status` enum('Absent','Half Day') DEFAULT NULL,
  `manager_remarks` varchar(500) DEFAULT NULL,
  `requested_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `reviewed_by` int DEFAULT NULL,
  `reviewed_at` datetime DEFAULT NULL,
  PRIMARY KEY (`request_id`),
  KEY `idx_missed_manager_status` (`manager_id`,`request_status`),
  KEY `idx_missed_employee_date` (`user_id`,`attendance_date`),
  KEY `idx_missed_attendance` (`attendance_id`)
) ENGINE=InnoDB AUTO_INCREMENT=8 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `missed_checkout_requests`
--

LOCK TABLES `missed_checkout_requests` WRITE;
/*!40000 ALTER TABLE `missed_checkout_requests` DISABLE KEYS */;
INSERT INTO `missed_checkout_requests` VALUES (1,3,6,13,'2026-12-10','i was in metting till 8 pm so i forgot','Rejected',NULL,'Half Day','Missed Check Out request rejected by manager.','2026-12-10 14:37:00',13,'2026-12-10 14:38:43'),(2,4,6,13,'2026-12-10','sfagnhgjm','Approved','18:20:00',NULL,NULL,'2026-12-10 14:40:18',13,'2026-12-10 14:40:46'),(3,5,6,13,'2026-12-10','3e4warstdyhj','Approved','20:48:00',NULL,NULL,'2026-12-10 14:42:19',13,'2026-12-10 14:42:57'),(4,6,6,13,'2026-12-10','esjdakfhje','Approved','22:49:00',NULL,NULL,'2026-12-10 14:44:00',13,'2026-12-10 14:44:33'),(5,23,6,13,'2026-12-10','i was in meeting','Approved','23:30:00',NULL,NULL,'2026-12-10 17:24:54',13,'2026-12-10 17:25:32'),(6,27,6,13,'2026-12-11','due hwd','Approved','17:48:00',NULL,NULL,'2026-12-11 17:04:33',13,'2026-12-14 10:54:06'),(7,29,6,13,'2026-12-14','working','Pending',NULL,NULL,NULL,'2026-12-14 15:41:10',NULL,NULL);
/*!40000 ALTER TABLE `missed_checkout_requests` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-12-22 14:33:57
